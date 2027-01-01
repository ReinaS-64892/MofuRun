// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.IO;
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
        static readonly string[] Platforms = { UploadTarget.Windows.Label, UploadTarget.Android.Label };
        UploadTarget platform = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android
            ? UploadTarget.Android : UploadTarget.Windows;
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

        public void Draw()
        {
            if (!BuildAndTest.Running)
            {
                var selected = Available() ? Selection.activeGameObject : null;
                if (target != selected)
                {
                    target = selected;
                    avatarName = target ? target.name : "";
                    description = status = "";
                    verifyInEditor = false;
                }
            }
            using (new EditorGUI.DisabledScope(BuildAndTest.Running))
            {
                int index = platform == UploadTarget.Android ? 1 : 0;
                int choice = EditorGUILayout.Popup("アップロード先", index, Platforms);
                if (choice != index)
                {
                    platform = choice == 1 ? UploadTarget.Android : UploadTarget.Windows;
                    verifyInEditor = false;
                    status = "";
                }
                if (!platform.Active)
                {
                    var active = EditorUserBuildSettings.activeBuildTarget;
                    string hint = active == BuildTarget.iOS ? "iOS のアバター送信は未対応です。" : "";
                    EditorGUILayout.HelpBox($"{hint}現在の Unity ターゲットは {active} です。送信には Unity と SDK を {platform.Label} に合わせてください。",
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
                if (platform == UploadTarget.Android)
                    EditorGUILayout.HelpBox("Android 版は VRChat/Mobile の Toon Lit、Diffuse、MatCap Lit、Bumped Diffuse、Standard Lite に対応します。", MessageType.Info);
            }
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
                    EditorGUILayout.HelpBox($"既存アバターは公開範囲を維持して {platform.Label} 版を更新します。予約中の ID は新規作成を再開します。", MessageType.Info);
                }
                verifyInEditor = EditorGUILayout.ToggleLeft("Unity Editor で AssetBundle を読み戻して検査する", verifyInEditor);
                EditorGUILayout.HelpBox("実験版。SDK の Build は実行しません。最終確認後に MofuRun の出力を SDK で送信します。", MessageType.Warning);
                using (new EditorGUI.DisabledScope(!platform.Active || EditorApplication.isCompiling || EditorApplication.isUpdating))
                    if (GUILayout.Button($"{platform.Label} 版をビルドしてアップロード…", GUILayout.Height(30)))
                        StartUpload(platform);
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

        async void StartUpload(UploadTarget selected)
        {
            if (!MofuRunSettings.UploadEnabled || operation != null || BuildAndTest.Running) return;
            var root = target;
            bool verify = verifyInEditor;
            var folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", $"MofuRun-{Guid.NewGuid():N}");
            operation = new CancellationTokenSource();
            var token = operation.Token;
            BuildAndTest.Running = true;
            bool sending = false;
            try
            {
                BuildProgress.Begin("Upload", root.name);
                Publication.RequireScene(root, selected);
                if (Selection.activeGameObject != root) throw new InvalidOperationException("対象を選択し直してください。");
                Directory.CreateDirectory(folder);
                var sdk = new SdkPublisher();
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
                status = "中止しました。" + (sending ? "再試行前に SDK で反映状況を確認してください。" : "");
                BuildProgress.Finish(status, Progress.Status.Canceled);
            }
            catch (Exception e)
            {
                status = e.Message + (sending ? " 再試行前に SDK で反映状況を確認してください。" : "");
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
