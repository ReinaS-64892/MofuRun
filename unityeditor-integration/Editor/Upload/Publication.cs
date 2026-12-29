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
    // Only the editor adapter talks to VRChat. Never forward a session to the CLI.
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
            VRCCopyrightAgreement.CheckCopyrightAgreement(manager, avatar);

        public Task<VRCAvatar> Upload(VRCAvatar avatar, string file, string image, Action<string, float> progress, CancellationToken token)
        {
            if (avatar.PendingUpload)
                return VRCApi.CreateNewAvatar(avatar.ID, avatar, file, image, progress, token);
            return VRCApi.UpdateAvatarBundle(avatar.ID, avatar, file, progress, token);
        }
    }

    internal sealed class Publication
    {
        readonly IPublisher sdk;
        readonly PipelineManager manager;
        readonly string account;
        readonly HashSet<(string, int)> packages;
        internal readonly VRCAvatar Destination;

        static HashSet<(string, int)> Windows(VRCAvatar avatar)
        {
            var result = new HashSet<(string, int)>();
            if (avatar.UnityPackages != null)
                foreach (var item in avatar.UnityPackages)
                    if (item.Platform == "standalonewindows" && !string.IsNullOrEmpty(item.AssetUrl))
                        result.Add((item.AssetUrl, item.AssetVersion));
            return result;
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
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64 ||
                Application.unityVersion != "6000.0.67f1")
                throw new InvalidOperationException("Unity 6000.0.67f1 で Windows x64 に切り替えてください。");
        }

        static void CheckId(string id)
        {
            if (id == null || !id.StartsWith("avtr_", StringComparison.Ordinal) ||
                !Guid.TryParseExact(id.Substring(5), "D", out var guid) || guid == Guid.Empty || id != $"avtr_{guid:D}")
                throw new InvalidOperationException("Blueprint ID が不正です。");
        }

        Publication(IPublisher sdk, PipelineManager manager, string owner, VRCAvatar avatar)
        {
            this.sdk = sdk;
            this.manager = manager;
            account = owner;
            Destination = avatar;
            packages = Windows(avatar);
        }

        internal static async Task<Publication> Prepare(IPublisher sdk, GameObject root, string name,
            string description, CancellationToken token)
        {
            RequireScene(root);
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
            RequireScene(root);
            if (root.GetComponent<PipelineManager>() != manager || (manager && manager.blueprintId != initial) ||
                sdk.Account != owner || avatar.ID != id || avatar.AuthorId != owner ||
                string.IsNullOrEmpty(avatar.ReleaseStatus) || (create && !avatar.PendingUpload) ||
                (avatar.PendingUpload && avatar.ReleaseStatus != "private"))
                throw new InvalidOperationException("所有者、公開範囲、予約状態、またはシーンの ID を確認できませんでした。");
            if (create)
            {
                if (!manager) manager = Undo.AddComponent<PipelineManager>(root);
                Undo.RecordObject(manager, "MofuRun: Assign Blueprint ID");
                manager.blueprintId = id;
                if (PrefabUtility.IsPartOfPrefabInstance(manager))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
            }
            return new Publication(sdk, manager, owner, avatar);
        }

        internal void Check(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!manager || manager.blueprintId != Destination.ID || sdk.Account != account)
                throw new InvalidOperationException("アカウントまたは送信先が変わりました。");
            RequireScene(manager.gameObject);
        }

        internal async Task Send(UploadBundle bundle, Action<string, float> progress, CancellationToken token)
        {
            Check(token);
            bundle.Check(Destination);
            await sdk.Consent(manager, Destination);
            Check(token);
            var current = await sdk.Read(Destination.ID, token);
            Check(token);
            if (current.ID != Destination.ID || current.AuthorId != account ||
                current.ReleaseStatus != Destination.ReleaseStatus || current.Version != Destination.Version ||
                current.PendingUpload != Destination.PendingUpload || !packages.SetEquals(Windows(current)))
                throw new InvalidOperationException("ビルド中に送信先が変更されました。再ビルドしてください。");
            bundle.Check(current);
            var reply = await sdk.Upload(current, bundle.Path, bundle.Image, progress, token);
            bool Accepted(VRCAvatar result) => result.ID == Destination.ID && result.AuthorId == account &&
                result.ReleaseStatus == Destination.ReleaseStatus && !result.PendingUpload &&
                Windows(result).Any(package => !packages.Contains(package));
            if (!Accepted(reply) && !Accepted(await sdk.Read(Destination.ID, token)))
                throw new InvalidOperationException("Windows 版の更新を確認できません。再試行前に SDK で確認してください。");
        }
    }
}
#endif
