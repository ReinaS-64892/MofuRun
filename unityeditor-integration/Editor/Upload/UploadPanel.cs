// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;

namespace MofuRun.Unity.Editor
{
    internal sealed class UploadPanel : MofuRunWindow.IUpload
    {
        const string Title = "MofuRun Upload";
        static readonly string[] Backends = { "この Unity Editor", "VRCSDK-CLI" };
        static readonly string[] Platforms = UploadTarget.All.Select(t => t.Label).ToArray();
        UploadTarget platform = UploadTarget.All.FirstOrDefault(t => t.Build == EditorUserBuildSettings.activeBuildTarget)
            ?? UploadTarget.Windows;
        readonly bool[] included = { true, false, false };
        bool cli;
        int profile;
        // Consent belongs to a scene instance, even before a Blueprint ID is assigned.
        static readonly HashSet<GameObject> ConfirmedAvatars = new HashSet<GameObject>();
        bool RightsConfirmed => target && ConfirmedAvatars.Contains(target);
        GUIStyle rightsStyle;
        GameObject target;
        string avatarName, description, status;
        bool verifyInEditor;
        CancellationTokenSource operation;

        static bool Available()
        {
            var avatar = Selection.activeGameObject;
            return !BuildAndTest.Running && Selection.objects.Length == 1 && avatar && avatar.scene.IsValid() &&
                (!PrefabUtility.IsPartOfPrefabInstance(avatar) || PrefabUtility.IsAnyPrefabInstanceRoot(avatar)) &&
                avatar.GetComponent<VRCAvatarDescriptor>();
        }

        [InitializeOnLoadMethod]
        static void Register() => MofuRunWindow.CreateUpload = () => new UploadPanel();

        public bool IsUploading => operation != null;
        public void Cancel() => operation?.Cancel();

        void ResetOptions()
        {
            verifyInEditor = false;
            status = "";
        }

        public void Draw()
        {
            if (!BuildAndTest.Running)
            {
                var selected = Available() ? Selection.activeGameObject : null;
                if (target != selected)
                {
                    target = selected;
                    ConfirmedAvatars.RemoveWhere(avatar => !avatar);
                    avatarName = target ? target.name : "";
                    description = "";
                    ResetOptions();
                }
            }
            using (new EditorGUI.DisabledScope(BuildAndTest.Running))
            {
                bool useCli = EditorGUILayout.Popup("Upload Backend", cli ? 1 : 0, Backends) == 1;
                if (cli != useCli)
                {
                    cli = useCli;
                    ResetOptions();
                }
                if (cli)
                {
                    int next = Math.Max(0, EditorGUILayout.IntField("CLI プロファイル", profile));
                    if (next != profile)
                    {
                        profile = next;
                        ResetOptions();
                    }
                    EditorGUILayout.LabelField("アップロード先");
                    for (int i = 0; i < included.Length; i++)
                    {
                        bool value = EditorGUILayout.ToggleLeft(Platforms[i], included[i]);
                        if (value == included[i]) continue;
                        included[i] = value;
                        ResetOptions();
                    }
                    EditorGUILayout.HelpBox("実行パスは Settings の「実験的機能」で変更できます。事前に CLI でログインしてください。選択した順序にかかわらず上から順に送信します。", MessageType.Info);
                }
                else
                {
                    int index = Array.IndexOf(UploadTarget.All, platform);
                    int choice = EditorGUILayout.Popup("アップロード先", index, Platforms);
                    if (choice != index)
                    {
                        platform = UploadTarget.All[choice];
                        ResetOptions();
                    }
                }
                if (!cli && !platform.Active)
                {
                    var active = EditorUserBuildSettings.activeBuildTarget;
                    EditorGUILayout.HelpBox($"現在の Unity ターゲットは {active} です。送信には Unity と SDK を {platform.Label} に合わせてください。",
                        MessageType.Warning);
                    if (active != platform.Build)
                    {
                        var group = BuildPipeline.GetBuildTargetGroup(platform.Build);
                        if (!BuildPipeline.IsBuildTargetSupported(group, platform.Build))
                            EditorGUILayout.HelpBox($"Unity Hub で {platform.Label} の Build Support を追加してください。", MessageType.Info);
                        else if (GUILayout.Button($"Unity のビルドターゲットを {platform.Label} に切り替える"))
                        {
                            status = EditorUserBuildSettings.SwitchActiveBuildTargetAsync(group, platform.Build)
                                ? "切り替え後に対象を確認してください。" : "ターゲットを切り替えられませんでした。";
                        }
                    }
                }
                if (cli ? included[1] : platform == UploadTarget.Android)
                    EditorGUILayout.HelpBox("Android 版は VRChat/Mobile の Toon Lit、Diffuse、MatCap Lit、Bumped Diffuse、Standard Lite に対応します。", MessageType.Info);
                if (cli ? included[2] : platform == UploadTarget.IOS)
                    EditorGUILayout.HelpBox("iOS 版は VRChat/Mobile の Toon Lit と Diffuse に対応します。", MessageType.Info);
            }
            var targets = cli ? UploadTarget.All.Where((t, i) => included[i]).ToArray() : new[] { platform };
            string labels = string.Join(" / ", targets.Select(t => t.Label));
            if (targets.Length == 0) EditorGUILayout.HelpBox("アップロード先を選択してください。", MessageType.Info);
            if (!target)
            {
                EditorGUILayout.HelpBox("Hierarchy からアバターを選び直してください。", MessageType.Warning);
                return;
            }
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("アバター", target, typeof(GameObject), true);
            var manager = target.GetComponent<PipelineManager>();
            var id = manager ? manager.blueprintId : null;
            using (new EditorGUI.DisabledScope(BuildAndTest.Running))
            {
                if (string.IsNullOrEmpty(id))
                {
                    EditorGUILayout.LabelField("新規作成（非公開）");
                    avatarName = EditorGUILayout.TextField("名前", avatarName);
                    EditorGUILayout.LabelField("説明");
                    description = EditorGUILayout.TextArea(description, GUILayout.Height(60));
                }
                else
                {
                    EditorGUILayout.SelectableLabel(id, GUILayout.Height(22));
                    if (targets.Length > 0)
                        EditorGUILayout.HelpBox($"既存アバターは公開範囲を維持して {labels} 版を更新します。", MessageType.Info);
                }
                verifyInEditor = EditorGUILayout.ToggleLeft("Unity Editor で AssetBundle を読み戻して検査する", verifyInEditor);
                EditorGUILayout.HelpBox(cli
                    ? "実験版。CLI の応答では所有者とプラットフォーム別の更新を確認できません。送信後は SDK で確認してください。"
                    : "実験版。SDK の Build は実行しません。最終確認後に MofuRun の出力を SDK で送信します。", MessageType.Warning);
                EditorGUILayout.LabelField("VRChat 利用規約第8節に基づき、アップロードするコンテンツに関する権利を確認してください。", EditorStyles.wordWrappedLabel);
                rightsStyle ??= new GUIStyle(EditorStyles.toggle) { wordWrap = true, fixedHeight = 0 };
                bool confirmed = GUILayout.Toggle(RightsConfirmed,
                    "私は、このコンテンツに含まれるすべてのアセットについて、VRChat へのアップロードおよび同利用規約に定められたライセンスの付与に必要な権利・許可を有していることを明示します。", rightsStyle);
                if (confirmed != RightsConfirmed)
                {
                    if (confirmed) ConfirmedAvatars.Add(target);
                    else ConfirmedAvatars.Remove(target);
                }
                using (new EditorGUI.DisabledScope(targets.Length == 0 || (!cli && !platform.Active) ||
                    EditorApplication.isCompiling || EditorApplication.isUpdating))
                    if (GUILayout.Button("ビルドしてアップロード…", GUILayout.Height(30)))
                        StartUpload(targets);
            }
            if (operation != null && GUILayout.Button("中止")) operation.Cancel();
            EditorGUILayout.LabelField(operation != null ? BuildProgress.Status : status, EditorStyles.wordWrappedLabel);
        }

        static byte[] Thumbnail()
        {
            var path = EditorUtility.OpenFilePanelWithFilters("サムネイル", "", new[] { "PNG / JPEG", "png,jpg,jpeg" });
            if (string.IsNullOrEmpty(path)) throw new OperationCanceledException();
            var source = new Texture2D(2, 2);
            var output = new Texture2D(800, 600, TextureFormat.RGB24, false);
            try
            {
                if (!source.LoadImage(File.ReadAllBytes(path))) throw new IOException("画像を読み込めません。");
                source.wrapMode = TextureWrapMode.Clamp;
                float scale = Mathf.Min(source.width / 800f, source.height / 600f);
                var pixels = new Color32[800 * 600];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = source.GetPixelBilinear(.5f + (i % 800 - 399.5f) * scale / source.width,
                        .5f + (i / 800 - 299.5f) * scale / source.height);
                output.SetPixels32(pixels);
                return output.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(output);
            }
        }

        async Task UploadBatch(CliPublisher publisher, UploadTarget[] targets, GameObject root, string folder,
            bool verify, CancellationToken token, Action sending, Action<string> completed)
        {
            var manager = root.GetComponent<PipelineManager>();
            string id = manager ? manager.blueprintId : null;
            void CheckScene()
            {
                token.ThrowIfCancellationRequested();
                Publication.RequireScene(root);
                if (root.GetComponent<PipelineManager>() != manager || (manager && manager.blueprintId != id))
                    throw new InvalidOperationException("シーンの送信先が変更されました。");
            }

            BuildProgress.StartSection("送信先の確認", "VRCSDK-CLI でアカウントを確認中…", .01f);
            string account = await publisher.Account();
            string sender = $"VRCSDK-CLI #{profile}　{account}";
            var first = targets[0];
            byte[] image = null;
            CheckScene();
            if (string.IsNullOrEmpty(id))
            {
                if (string.IsNullOrWhiteSpace(avatarName)) throw new ArgumentException("名前を入力してください。");
                image = Thumbnail();
                if (!EditorUtility.DisplayDialog(Title,
                    $"{sender}\n「{avatarName}」の非公開 ID を予約し、名前と説明を送信します。\n中止しても予約は残ります。",
                    "予約する", "中止")) throw new OperationCanceledException();
                CheckScene();
                string reserved = await publisher.Reserve(first);
                BuildProgress.AddDiagnostics($"VRCSDK-CLI 予約 ID　{reserved}");
                var draft = await publisher.Read(reserved, first);
                CheckScene();
                if (draft.releaseStatus != "private") throw new InvalidOperationException("非公開の予約を確認できません。");
                manager = Publication.AssignId(root, manager, reserved);
                id = reserved;
                await publisher.Update(id, first, avatarName.Trim(), description ?? "");
            }
            var destination = await publisher.Read(id, first);
            CheckScene();
            if (image != null && destination.releaseStatus != "private")
                throw new InvalidOperationException("予約の公開範囲が変わりました。");

            BuildProgress.StartSection("Prefab", "共通の Prefab を準備中…", .05f);
            var prefab = Path.Combine(folder, "source.prefab");
            BuildAndTest.Snapshot(root, prefab);
            var bundles = new UploadBundle[targets.Length];
            string summary = "";
            float Fraction(int index) => .05f + .73f * index / targets.Length;
            for (int i = 0; i < targets.Length; i++)
            {
                CheckScene();
                var bundle = await UploadBundle.Build(prefab, id, targets[i], i == 0 ? image : null,
                    Fraction(i), Fraction(i + 1), token);
                if (verify)
                {
                    BuildProgress.StartSection("検査", $"{targets[i].Label} 版を検査中…", Fraction(i + 1));
                    bundle.VerifyInEditor();
                }
                bundles[i] = bundle;
                summary += $"\n{targets[i].Label}　{bundle.Size / 1048576d:F2} MiB";
            }

            CheckScene();
            BuildProgress.StartSection("最終確認", "送信内容を確認中", .8f);
            string verification = verify ? "読み戻し検査済み" : "読み戻し検査なし";
            if (!EditorUtility.DisplayDialog(Title,
                $"{sender}\n{destination.name}\n{id}\n公開範囲　{destination.releaseStatus}{summary}\n{verification}\n\n上から順に送信します。途中で中止しても送信済みの変更は残ります。",
                "送信する", "中止")) throw new OperationCanceledException();

            for (int i = 0; i < targets.Length; i++)
            {
                var current = targets[i];
                var bundle = bundles[i];
                BuildProgress.StartSection("送信", $"{current.Label} 版を送信中… ({i + 1}/{targets.Length})",
                    .82f + .17f * i / targets.Length);
                if (await publisher.Account() != account) throw new InvalidOperationException("アカウントが変わりました。");
                var remote = await publisher.Read(id, current);
                if (remote.releaseStatus != destination.releaseStatus || remote.name != destination.name)
                    throw new InvalidOperationException("送信先の公開範囲または名前が変わりました。");
                CheckScene();
                bundle.Check(id, current);
                sending();
                var reply = await publisher.Upload(id, current, bundle.Path, image: false);
                completed(current.Label);
                if (reply.releaseStatus != destination.releaseStatus)
                    throw new InvalidOperationException("送信先の公開範囲が変わりました。");
                if (bundle.Image != null)
                {
                    CheckScene();
                    bundle.Check(id, current);
                    await publisher.Upload(id, current, bundle.Image, image: true);
                }
            }
        }

        async void StartUpload(UploadTarget[] targets)
        {
            if (!MofuRunSettings.UploadEnabled || operation != null || BuildAndTest.Running) return;
            if (cli && !RightsConfirmed)
            {
                EditorUtility.DisplayDialog(Title, "権利確認にチェックがついていないため、VRCSDK-CLI でのアップロードを実行できません。", "OK");
                return;
            }
            var selected = targets[0];
            bool consent = RightsConfirmed;
            var root = target;
            bool verify = verifyInEditor;
            var folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", $"MofuRun-{Guid.NewGuid():N}");
            operation = new CancellationTokenSource();
            var token = operation.Token;
            BuildAndTest.Running = true;
            bool sending = false;
            string completed = "";
            string Partial() => completed.Length == 0 ? "" : $"送信済み　{completed}\n";
            try
            {
                BuildProgress.Begin("Upload", root.name);
                Publication.RequireScene(root);
                if (Selection.activeGameObject != root) throw new InvalidOperationException("対象を選択し直してください。");
                Directory.CreateDirectory(folder);
                if (cli)
                {
                    var publisher = new CliPublisher(profile, consent, token, MofuRunSettings.VrcSdkCliPath);
                    await UploadBatch(publisher, targets, root, folder, verify, token,
                        () => sending = true, label => completed += label + " ");
                    status = $"VRCSDK-CLI で送信しました。{completed}";
                    BuildProgress.Finish(status, Progress.Status.Succeeded);
                    return;
                }
                selected.RequireActive();
                var sdk = new SdkPublisher(consent);
                var account = sdk.Account;
                byte[] image = null;
                if (!root.TryGetComponent<PipelineManager>(out var manager) || string.IsNullOrEmpty(manager.blueprintId))
                {
                    if (string.IsNullOrWhiteSpace(avatarName)) throw new ArgumentException("名前を入力してください。");
                    image = Thumbnail();
                    if (!EditorUtility.DisplayDialog(Title,
                        $"{selected.Label} 版の「{avatarName}」の名前と説明を VRChat に送信し、非公開 ID を予約します。\n中止しても予約とシーンへの ID 設定は残ります。", "予約する", "中止"))
                        throw new OperationCanceledException();
                }
                BuildProgress.StartSection("送信先の確認", "SDK で送信先を確認中…", .02f);
                if (account != sdk.Account) throw new InvalidOperationException("アカウントが変わりました。");
                var job = await Publication.Prepare(sdk, root, selected, avatarName, description, token);
                var destination = job.Destination;
                if (destination.PendingUpload && image == null) image = Thumbnail();
                BuildProgress.StartSection("Prefab", "Prefab を準備中", .05f);
                var bundle = await UploadBundle.Build(root, folder, job, image, token);
                if (verify)
                {
                    BuildProgress.StartSection("検査", "Unity Editor で AssetBundle を検査中…", .8f);
                    bundle.VerifyInEditor();
                }
                job.Check(token);
                string verification = verify ? "読み戻し検査済み" : "読み戻し検査なし";
                string action = destination.PendingUpload ? $"{selected.Label} 版を新規作成" : $"{selected.Label} 版を更新";
                BuildProgress.StartSection("最終確認", "送信内容を確認中", .82f);
                if (!EditorUtility.DisplayDialog(Title,
                    $"{action}\n{destination.Name}\n{destination.ID}\n公開範囲　{destination.ReleaseStatus}\n{bundle.Size / 1048576d:F2} MiB\n{verification}\n\n生成した .vrca をそのまま VRChat に送信しますか？",
                    action, "中止")) throw new OperationCanceledException();
                sending = true;
                BuildProgress.StartSection("送信", "SDK で権利確認・送信中…", .85f);
                var progress = new System.Progress<float>(value =>
                {
                    if (operation != null && operation.Token == token)
                        BuildProgress.Report($"送信中 {value:P0}", Mathf.Lerp(.85f, .99f, value));
                });
                await job.Send(bundle, (_, p) => ((IProgress<float>)progress).Report(p), token);
                status = $"SDK で {selected.Label} 版の更新を確認しました。";
                BuildProgress.Finish(status, Progress.Status.Succeeded);
            }
            catch (OperationCanceledException)
            {
                status = Partial() + "中止しました。" + (sending ? "再試行前に SDK で反映状況を確認してください。" : "");
                BuildProgress.Finish(status, Progress.Status.Canceled);
            }
            catch (Exception e)
            {
                status = Partial() + e.Message + (sending ? " 再試行前に SDK で反映状況を確認してください。" : "");
                BuildProgress.Finish(status, Progress.Status.Failed);
            }
            finally
            {
                BuildAndTest.Running = false;
                operation.Dispose();
                operation = null;
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                catch (Exception e) { BuildProgress.AddDiagnostics($"MofuRun の一時ファイルを削除できませんでした。{e.Message}"); }
            }
        }
    }
}
#endif
