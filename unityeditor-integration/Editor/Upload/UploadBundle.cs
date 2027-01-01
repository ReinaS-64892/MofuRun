// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase.Editor.Api;
using FilePath = System.IO.Path;

namespace MofuRun.Unity.Editor
{
    internal sealed class UploadBundle
    {
        internal readonly string Path, Image;
        internal readonly long Size;
        readonly string id;
        readonly UploadTarget target;
        readonly byte[] digest, imageDigest;

        static byte[] Hash(string file)
        {
            using var stream = File.OpenRead(file);
            using var sha = SHA256.Create();
            return sha.ComputeHash(stream);
        }

        internal void Check(VRCAvatar avatar, UploadTarget expected)
        {
            if (target != expected || avatar.ID != id || avatar.PendingUpload != (Image != null) ||
                !digest.SequenceEqual(Hash(Path)) || (Image != null && !imageDigest.SequenceEqual(Hash(Image))))
                throw new InvalidDataException("確認したファイルまたは送信先が変わりました。");
        }

        internal UploadBundle(string path, string blueprint, string image, UploadTarget target)
        {
            this.target = target;
            Path = path;
            Image = image;
            id = blueprint;
            Size = new FileInfo(path).Length;
            digest = Hash(path);
            if (image != null) imageDigest = Hash(image);
        }

        internal void VerifyInEditor()
        {
            var bundle = AssetBundle.LoadFromFile(Path);
            if (!bundle) throw new InvalidDataException("生成した AssetBundle を開けません。");
            try
            {
                var asset = bundle.GetAllAssetNames().Single();
                if (bundle.isStreamedSceneAssetBundle || bundle.name != FilePath.GetFileName(asset) + ".unity3d" ||
                    !Regex.IsMatch(asset, @"\Aassets/prefab-id-v1_" + Regex.Escape(id) + @"_[0-9]{10}\.prefab\z"))
                    throw new InvalidDataException("送信先とコンテナが一致しません。");
                var root = bundle.LoadAsset<GameObject>(asset);
                if (!root || root.name != FilePath.GetFileNameWithoutExtension(asset) ||
                    !root.TryGetComponent<PipelineManager>(out var manager) || manager.blueprintId != id ||
                    root.GetComponentInChildren<VRC.SDK3.VRCTestMarker>(true) ||
                    !root.TryGetComponent<VRCAvatarDescriptor>(out var descriptor) ||
                    !root.TryGetComponent<Animator>(out var animator) || !animator.avatar ||
                    !animator.avatar.isValid || !animator.avatar.isHuman)
                    throw new InvalidDataException("Blueprint ID、Descriptor、Humanoid またはテストマーカーが不正です。");
                if (root.GetComponentsInChildren<Transform>(true).Any(t =>
                    GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0) ||
                    VRC.SDK3.Validation.AvatarValidation.FindIllegalComponents(root).Any())
                    throw new InvalidDataException("禁止コンポーネントまたは Missing Script があります。");
                if (descriptor.expressionParameters &&
                    descriptor.expressionParameters.CalcTotalCost() > VRCExpressionParameters.MAX_PARAMETER_COST)
                    throw new InvalidDataException("Expression Parameters の同期容量を超えています。");
                if (!root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMesh) &&
                    !root.GetComponentsInChildren<MeshFilter>(true).Any(f => f.sharedMesh))
                    throw new InvalidDataException("メッシュがありません。");
            }
            finally { bundle.Unload(true); }
        }

        internal static async Task<UploadBundle> Build(GameObject root, string folder, Publication publication,
            byte[] thumbnail, CancellationToken token)
        {
            publication.Check(token);
            var prefab = FilePath.Combine(folder, "source.prefab");
            var output = FilePath.Combine(folder, "upload.vrca");
            var id = publication.Destination.ID;
            var request = new ServiceClient.Request
            {
                project = Directory.GetParent(Application.dataPath).FullName, input = prefab,
                output = output, mode = "avatar-build", blueprint = id
            };
            BuildAndTest.Snapshot(root, prefab);
            string image = null;
            if (publication.Destination.PendingUpload)
            {
                image = FilePath.Combine(folder, "thumbnail.png");
                File.WriteAllBytes(image, thumbnail);
            }
            if (publication.Target == UploadTarget.Android)
                await BuildAndroid(request, token);
            else
                await ServiceClient.Run(request, .05f, .78f, token);
            publication.Check(token);
            return new UploadBundle(output, id, image, publication.Target);
        }

        // The shared service client currently requests Windows builds only.
        // Pass the Android target explicitly so an older CLI cannot default to PC.
        static async Task BuildAndroid(ServiceClient.Request request, CancellationToken token)
        {
            var binary = await RuntimeManager.Resolve();
            token.ThrowIfCancellationRequested();
            using var guard = binary == RuntimeManager.BundledFolder ? null :
                RuntimeStore.Lock(new DirectoryInfo(binary).Parent.Name);
            string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
            var info = new System.Diagnostics.ProcessStartInfo(RuntimeStore.Executable(binary),
                $"{Quote(request.input)} {Quote(request.output)} --project {Quote(request.project)} " +
                "--avatar-build --build-target android --progress-jsonl")
            {
                WorkingDirectory = request.project,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            RuntimeManager.Configure(info);
            info.EnvironmentVariables["Uni"] = binary;
            info.EnvironmentVariables["ULAC_AVATAR_ID"] = request.blueprint;
            BuildProgress.StartSection("CLI", "Android 版をビルド中…", .05f);
            await BuildProgress.Run(info, .05f, .78f, token);
        }
    }
}
#endif
