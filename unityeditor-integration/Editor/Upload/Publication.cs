// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;
using VRC.SDKBase.Editor.Api;
using VRC.SDK3.Avatars.Components;

namespace MofuRun.Unity.Editor
{
    // The in-editor SDK owns its session. The external CLI uses its own profile.
    internal interface IPublisher
    {
        string Account { get; }
        Task<string> Reserve(string name, string description, CancellationToken token);
        Task<VRCAvatar> Read(string id, CancellationToken token);
        Task Consent(PipelineManager manager, VRCAvatar avatar);
        Task<VRCAvatar> Upload(VRCAvatar avatar, string file, string image, Action<string, float> progress, CancellationToken token);
    }

    internal sealed class SdkPublisher : IPublisher
    {
        readonly bool rightsConfirmed;

        internal SdkPublisher(bool rightsConfirmed) => this.rightsConfirmed = rightsConfirmed;

        public string Account
        {
            get
            {
                var user = APIUser.CurrentUser;
                if (user == null || string.IsNullOrEmpty(user.id) || !user.canPublishAvatars)
                    throw new InvalidOperationException("アバターを投稿できるアカウントで SDK にログインしてください。");
                return user.id;
            }
        }

        public async Task<string> Reserve(string name, string description, CancellationToken token)
        {
            var draft = new VRCAvatar { Name = name, ReleaseStatus = "private", Description = description, Tags = new List<string>() };
            return (await VRCApi.CreateAvatarRecord(draft, cancellationToken: token)).ID;
        }

        public Task<VRCAvatar> Read(string id, CancellationToken token) =>
            VRCApi.GetAvatar(id, forceRefresh: true, cancellationToken: token);

        public Task Consent(PipelineManager manager, VRCAvatar avatar) =>
            rightsConfirmed ? Task.CompletedTask : VRCCopyrightAgreement.CheckCopyrightAgreement(manager, avatar);

        public Task<VRCAvatar> Upload(VRCAvatar avatar, string file, string image, Action<string, float> progress, CancellationToken token)
        {
            if (avatar.PendingUpload)
                return VRCApi.CreateNewAvatar(avatar.ID, avatar, file, image, progress, token);
            return VRCApi.UpdateAvatarBundle(avatar.ID, avatar, file, progress, token);
        }
    }

    // The SDK derives the upload platform from Unity. Pin the same choice from
    // the initial reservation through the package comparison after delivery.
    internal sealed class UploadTarget
    {
        internal static readonly UploadTarget Windows = new UploadTarget(
            BuildTarget.StandaloneWindows64, "standalonewindows", "Windows x64");
        internal static readonly UploadTarget Android = new UploadTarget(
            BuildTarget.Android, "android", "Android");
        internal static readonly UploadTarget IOS = new UploadTarget(
            BuildTarget.iOS, "ios", "iOS");
        internal static readonly UploadTarget[] All = { Windows, Android, IOS };
        internal string CliPlatform => this == Windows ? "win" : Platform;

        internal readonly BuildTarget Build;
        internal readonly string Platform, Label;
        internal bool Active => EditorUserBuildSettings.activeBuildTarget == Build && VRC.Tools.Platform == Platform;

        UploadTarget(BuildTarget build, string platform, string label)
        {
            Build = build;
            Platform = platform;
            Label = label;
        }

        internal void RequireActive()
        {
            if (!Active || Application.unityVersion != "6000.0.67f1")
                throw new InvalidOperationException($"Unity 6000.0.67f1 で Unity と SDK のターゲットを {Label} に合わせてください。");
        }
    }

    internal sealed class Publication
    {
        readonly IPublisher sdk;
        readonly PipelineManager manager;
        readonly string account;
        readonly HashSet<(string, int)> packages;
        internal readonly VRCAvatar Destination;
        internal readonly UploadTarget Target;

        HashSet<(string, int)> Packages(VRCAvatar avatar)
        {
            var result = new HashSet<(string, int)>();
            if (avatar.UnityPackages != null)
                foreach (var item in avatar.UnityPackages)
                    if (item.Platform == Target.Platform && !string.IsNullOrEmpty(item.AssetUrl))
                        result.Add((item.AssetUrl, item.AssetVersion));
            return result;
        }

        internal static void RequireScene(GameObject root, UploadTarget target)
        {
            RequireScene(root);
            target.RequireActive();
        }

        internal static void RequireScene(GameObject root)
        {
            if (!root || !root.scene.IsValid() || !root.scene.isLoaded || !root.activeInHierarchy ||
                EditorUtility.IsPersistent(root) || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || !root.TryGetComponent<VRCAvatarDescriptor>(out var descriptor) ||
                !descriptor.enabled || !root.TryGetComponent<Animator>(out var animator) || !animator.isHuman ||
                root.GetComponents<PipelineManager>().Length > 1 ||
                (PrefabUtility.IsPartOfPrefabInstance(root) && !PrefabUtility.IsAnyPrefabInstanceRoot(root)))
                throw new InvalidOperationException("シーンの有効な Humanoid アバターのルートを選択してください。");
        }

        internal static void CheckId(string id)
        {
            if (id == null || !id.StartsWith("avtr_", StringComparison.Ordinal) ||
                !Guid.TryParseExact(id.Substring(5), "D", out var guid) || guid == Guid.Empty || id != $"avtr_{guid:D}")
                throw new InvalidOperationException("Blueprint ID が不正です。");
        }

        Publication(IPublisher sdk, PipelineManager manager, string owner, VRCAvatar avatar, UploadTarget target)
        {
            this.sdk = sdk;
            this.manager = manager;
            account = owner;
            Destination = avatar;
            Target = target;
            packages = Packages(avatar);
        }

        internal static async Task<Publication> Prepare(IPublisher sdk, GameObject root, UploadTarget target, string name,
            string description, CancellationToken token)
        {
            RequireScene(root, target);
            token.ThrowIfCancellationRequested();
            var owner = sdk.Account;
            var manager = root.GetComponent<PipelineManager>();
            var initial = manager ? manager.blueprintId : null;
            bool create = string.IsNullOrEmpty(initial);
            if (create && string.IsNullOrWhiteSpace(name)) throw new ArgumentException("名前を入力してください。");
            var id = create ? await sdk.Reserve(name.Trim(), description ?? "", token) : initial;
            CheckId(id);
            token.ThrowIfCancellationRequested();
            var avatar = await sdk.Read(id, token);
            token.ThrowIfCancellationRequested();
            RequireScene(root, target);
            if (root.GetComponent<PipelineManager>() != manager || (manager && manager.blueprintId != initial) ||
                sdk.Account != owner || avatar.ID != id || avatar.AuthorId != owner ||
                string.IsNullOrEmpty(avatar.ReleaseStatus) || (create && !avatar.PendingUpload) ||
                (avatar.PendingUpload && avatar.ReleaseStatus != "private"))
                throw new InvalidOperationException("所有者、公開範囲、予約状態、またはシーンの ID を確認できませんでした。");
            if (create) manager = AssignId(root, manager, id);
            return new Publication(sdk, manager, owner, avatar, target);
        }

        internal static PipelineManager AssignId(GameObject root, PipelineManager manager, string id)
        {
            if (!manager) manager = Undo.AddComponent<PipelineManager>(root);
            Undo.RecordObject(manager, "MofuRun: Assign Blueprint ID");
            manager.blueprintId = id;
            if (PrefabUtility.IsPartOfPrefabInstance(manager))
                PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
            return manager;
        }

        internal void Check(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!manager || manager.blueprintId != Destination.ID || sdk.Account != account)
                throw new InvalidOperationException("アカウントまたは送信先が変わりました。");
            RequireScene(manager.gameObject, Target);
        }

        internal async Task Send(UploadBundle bundle, Action<string, float> progress, CancellationToken token)
        {
            Check(token);
            bundle.Check(Destination, Target);
            await sdk.Consent(manager, Destination);
            Check(token);
            var current = await sdk.Read(Destination.ID, token);
            Check(token);
            if (current.ID != Destination.ID || current.AuthorId != account ||
                current.ReleaseStatus != Destination.ReleaseStatus || current.Version != Destination.Version ||
                current.PendingUpload != Destination.PendingUpload || !packages.SetEquals(Packages(current)))
                throw new InvalidOperationException("ビルド中に送信先が変更されました。再ビルドしてください。");
            bundle.Check(current, Target);
            var reply = await sdk.Upload(current, bundle.Path, bundle.Image, progress, token);
            bool Accepted(VRCAvatar result) => result.ID == Destination.ID && result.AuthorId == account &&
                result.ReleaseStatus == Destination.ReleaseStatus && !result.PendingUpload &&
                Packages(result).Any(package => !packages.Contains(package));
            if (!Accepted(reply) && !Accepted(await sdk.Read(Destination.ID, token)))
                throw new InvalidOperationException($"{Target.Label} 版の更新を確認できません。再試行前に SDK で確認してください。");
        }
    }
}
#endif
