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
        const string Menu = "GameObject/MofuRun/Build And Upload...";
        const string Title = "MofuRun Upload";
        GameObject target;
        string avatarName, description, status;
        bool verifyInEditor;
        CancellationTokenSource operation;

        [MenuItem(Menu, true)]
        static bool Available() => BuildAndTest.ValidateHierarchy() &&
            Selection.activeGameObject.GetComponent<VRCAvatarDescriptor>();

        [InitializeOnLoadMethod]
        static void Register() => MofuRunWindow.CreateUpload = () => new UploadPanel();

        [MenuItem(Menu, false, 11)]
        static void Open()
        {
            if (Available()) MofuRunWindow.OpenUpload();
        }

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
            if (!target)
            {
                EditorGUILayout.HelpBox("Hierarchy からアバターを選び直してください。", MessageType.Warning);
                return;
            }
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Windows x64", target, typeof(GameObject), true);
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
                    EditorGUILayout.HelpBox("既存アバターは公開範囲を維持して Windows 版を更新します。予約中の ID は新規作成を再開します。", MessageType.Info);
                }
                verifyInEditor = EditorGUILayout.ToggleLeft("Unity Editor で AssetBundle を読み戻して検査する", verifyInEditor);
                EditorGUILayout.HelpBox("実験版。SDK の Build は実行しません。最終確認後に MofuRun の出力を SDK で送信します。", MessageType.Warning);
                if (GUILayout.Button("ビルドしてアップロード…", GUILayout.Height(30))) StartUpload();
            }
            if (operation != null && GUILayout.Button("中止")) operation.Cancel();
            EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
        }

        void Report(string text)
        {
            status = text;
            BuildAndTest.Report(text);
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

        async void StartUpload()
        {
            if (operation != null || BuildAndTest.Running) return;
            var root = target;
            bool verify = verifyInEditor;
            var folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", $"MofuRun-{Guid.NewGuid():N}");
            operation = new CancellationTokenSource();
            var token = operation.Token;
            BuildAndTest.Running = true;
            bool sending = false;
            try
            {
                Publication.RequireScene(root);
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
                        $"「{avatarName}」の名前と説明を VRChat に送信し、非公開 ID を予約します。\n中止しても予約とシーンへの ID 設定は残ります。", "予約する", "中止"))
                        throw new OperationCanceledException();
                }
                Report("SDK で送信先を確認中…");
                if (account != sdk.Account) throw new InvalidOperationException("アカウントが変わりました。");
                var job = await Publication.Prepare(sdk, root, avatarName, description, token);
                var destination = job.Destination;
                if (destination.PendingUpload && image == null) image = Thumbnail();
                Report("MofuRun でビルド中…");
                var bundle = await UploadBundle.Build(root, folder, job, image, token);
                if (verify)
                {
                    Report("Unity Editor で AssetBundle を検査中…");
                    bundle.VerifyInEditor();
                }
                job.Check(token);
                string verification = verify ? "読み戻し検査済み" : "読み戻し検査なし";
                string action = destination.PendingUpload ? "新規作成" : "Windows 版を更新";
                if (!EditorUtility.DisplayDialog(Title,
                    $"{action}\n{destination.Name}\n{destination.ID}\n公開範囲　{destination.ReleaseStatus}\n{bundle.Size / 1048576d:F2} MiB\n{verification}\n\n生成した .vrca をそのまま VRChat に送信しますか？",
                    action, "中止")) throw new OperationCanceledException();
                sending = true;
                Report("SDK で権利確認・送信中…");
                var progress = new Progress<float>(value => { if (operation != null && operation.Token == token) Report($"送信中 {value:P0}"); });
                await job.Send(bundle, (_, p) => ((IProgress<float>)progress).Report(p), token);
                Report("SDK で Windows 版の更新を確認しました。");
                Debug.Log("MofuRun: " + status, root);
            }
            catch (OperationCanceledException) { Report("中止しました。" + (sending ? "再試行前に SDK で反映状況を確認してください。" : "")); }
            catch (Exception e)
            {
                Report(e.Message + (sending ? " 再試行前に SDK で反映状況を確認してください。" : ""));
                Debug.LogError("MofuRun: " + status, root);
            }
            finally
            {
                BuildAndTest.Running = false;
                operation.Dispose();
                operation = null;
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                catch (Exception e) { Debug.LogWarning($"MofuRun の一時ファイルを削除できませんでした。{e.Message}"); }
            }
        }
    }
}
#endif
