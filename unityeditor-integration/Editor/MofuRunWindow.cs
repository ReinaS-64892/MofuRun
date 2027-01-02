// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MofuRun.Unity.Editor
{
    internal sealed class MofuRunWindow : EditorWindow
    {
        internal interface IUpload
        {
            bool IsUploading { get; }
            void Draw();
            void Cancel();
        }

        internal static Func<IUpload> CreateUpload;
        enum Tab { Main, Upload, Settings }
        static readonly string[] Tabs = { "Main", "Settings" };
        static readonly string[] TabsWithUpload = { "Main", "Upload", "Settings" };
        [SerializeField] Tab tab;
        IUpload upload;
        Vector2 scroll;
        bool showTimings = true, showTools = true, showDiagnostics, showLog;
        Vector2 diagnosticScroll, logScroll;
        GUIStyle durationStyle, componentToggleStyle;
        string serverStatus = "MofuRun Server : 確認中";
        double nextServerCheck;
        bool checkingServer;

        [MenuItem("Tools/MofuRun")]
        internal static void Open()
        {
            var window = GetWindow<MofuRunWindow>("MofuRun");
            window.Focus();
            window.tab = Tab.Settings;
            window.scroll = Vector2.zero;
            window.Repaint();
        }

        void OnEnable()
        {
            minSize = new Vector2(460, 380);
            RuntimeManager.Changed += Repaint;
            BuildProgress.Changed += Repaint;
        }

        void OnDisable()
        {
            RuntimeManager.Changed -= Repaint;
            BuildProgress.Changed -= Repaint;
            upload?.Cancel();
        }

        void OnSelectionChange() => Repaint();
        void OnHierarchyChange() => Repaint();

        async void OnInspectorUpdate()
        {
            if (tab != Tab.Main || checkingServer || EditorApplication.timeSinceStartup < nextServerCheck) return;
            checkingServer = true;
            nextServerCheck = EditorApplication.timeSinceStartup + 2;
            try
            {
                var status = await RuntimeManager.ServerStatus();
                if (!this || serverStatus == status) return;
                serverStatus = status;
                Repaint();
            }
            finally { checkingServer = false; }
        }

        void OnGUI()
        {
            bool enabled = MofuRunSettings.UploadEnabled;
            // Keep serialized tab values stable when the middle tab is hidden.
            int selected = !enabled && tab != Tab.Main ? 1 : (int)tab;
            int index = GUILayout.Toolbar(selected, enabled ? TabsWithUpload : Tabs, EditorStyles.toolbarButton);
            var next = !enabled && index == 1 ? Tab.Settings : (Tab)index;
            if (next != tab)
            {
                GUI.FocusControl(null);
                scroll = Vector2.zero;
                tab = next;
                nextServerCheck = 0;
            }
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                EditorGUILayout.Space();
                switch (tab)
                {
                    case Tab.Main:
                        DrawMain();
                        break;
                    case Tab.Upload:
                        upload ??= CreateUpload?.Invoke();
                        if (upload != null) upload.Draw();
                        else EditorGUILayout.HelpBox("アップロードには VRChat SDK Base と Avatars 3.11.0-beta.1 以降が必要です。", MessageType.Info);
                        break;
                    case Tab.Settings:
                        DrawSettings();
                        break;
                }
            }
        }

        void DrawMain()
        {
            EditorGUILayout.LabelField(serverStatus);
            if (BuildAndTest.Running)
            {
                EditorGUILayout.LabelField(BuildProgress.Title, EditorStyles.boldLabel);
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), BuildProgress.Fraction,
                    $"{BuildProgress.Fraction:P0}");
                EditorGUILayout.LabelField(BuildProgress.Status, EditorStyles.wordWrappedLabel);
            }
            else
            {
                var candidate = BuildAndTest.TestBuildCandidate();
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!candidate || EditorApplication.isPlayingOrWillChangePlaymode))
                    {
                        if (GUILayout.Button("TestBuild", GUILayout.ExpandWidth(false)))
                            BuildAndTest.QueueSceneBuild(candidate, automatic: false);
                    }
                    EditorGUILayout.LabelField($": 待機中 : 候補 : {(candidate ? candidate.name : "なし")}");
                }
            }

            var result = BuildProgress.LastResult;
            if (result == null) return;
            EditorGUILayout.Space();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{result.Avatar} : {result.Outcome}", EditorStyles.boldLabel);
                    if (GUILayout.Button("Clear", GUILayout.Width(60)))
                    {
                        BuildProgress.ClearResult();
                        scroll = diagnosticScroll = logScroll = Vector2.zero;
                        return;
                    }
                }
                EditorGUILayout.LabelField(result.Message, EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space();
                Timing($"{result.Operation}  全体", result.TotalMs);
                showTimings = EditorGUILayout.Foldout(showTimings, "実行時間の内訳", true);
                if (showTimings)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        int row = 0;
                        foreach (var section in result.Sections)
                        {
                            Timing(section.name, section.ms, row++);
                            if (section.name != "CLI") continue;
                            using (new EditorGUI.IndentLevelScope())
                                foreach (var stage in result.Stages) Timing(stage.name, stage.ms, row++);
                        }
                    }
                }
                if (result.Tools.Length > 0)
                {
                    showTools = EditorGUILayout.Foldout(showTools, "NDMF ツール別のパス実行時間", true);
                    if (showTools)
                    {
                        int row = 0;
                        using (new EditorGUI.IndentLevelScope())
                            foreach (var tool in result.Tools)
                                Timing($"{tool.name}  ({tool.passes})", tool.milliseconds, row++);
                    }
                }
                DrawLog("CLI の診断", result.Diagnostics, ref showDiagnostics, ref diagnosticScroll);
                DrawLog("実行ログ", result.Log, ref showLog, ref logScroll);
            }
        }

        void Timing(string label, double milliseconds, int row = 0)
        {
            durationStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight };
            using (var line = new EditorGUILayout.HorizontalScope())
            {
                if (row % 2 == 1 && Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(line.rect, new Color(1f, 1f, 1f, EditorGUIUtility.isProSkin ? .06f : .18f));
                EditorGUILayout.LabelField(label);
                GUILayout.Label(FormattableString.Invariant($"{milliseconds / 1000:F3} s"), durationStyle, GUILayout.Width(96));
            }
        }

        static void DrawLog(string title, string text, ref bool expanded, ref Vector2 position)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                expanded = EditorGUILayout.Foldout(expanded, title, true);
                if (GUILayout.Button("Copy", GUILayout.Width(60))) EditorGUIUtility.systemCopyBuffer = text;
            }
            if (!expanded) return;
            using (var view = new EditorGUILayout.ScrollViewScope(position, GUILayout.Height(160)))
            {
                position = view.scrollPosition;
                EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel);
            }
        }

        void DrawSettings()
        {
            RuntimeManager.Draw();
            EditorGUILayout.LabelField("ユーザー設定", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("VRChat Avatars 出力パス");
            var path = BuildAndTest.ConfiguredDirectory();
            using (new EditorGUILayout.HorizontalScope())
            {
                var edited = EditorGUILayout.DelayedTextField(path);
                if (edited != path) MofuRunSettings.AvatarPath = edited;
                if (GUILayout.Button("参照…", GUILayout.Width(60)))
                {
                    var folder = EditorUtility.OpenFolderPanel("VRChat Avatars", path, "");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        GUI.FocusControl(null);
                        MofuRunSettings.AvatarPath = folder;
                    }
                }
            }
            if (string.IsNullOrEmpty(path))
                EditorGUILayout.HelpBox("VRChat Avatars の絶対パスを指定してください。", MessageType.Info);
            else if (!Path.IsPathFullyQualified(path))
                EditorGUILayout.HelpBox("絶対パスを指定してください。空欄で既定値に戻ります。", MessageType.Warning);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("推奨設定", EditorStyles.boldLabel);
            const string watchAvatars = "--watch-avatars";
            EditorGUILayout.LabelField(
                $"Steam で VRChat の「プロパティ」→「一般」→「起動オプション」に {watchAvatars} を追加して起動すると、ローカルでプレビュー中のアバターがビルドのたびに自動で再読み込みされます。",
                EditorStyles.wordWrappedLabel);
            if (GUILayout.Button($"{watchAvatars} をコピー"))
                EditorGUIUtility.systemCopyBuffer = watchAvatars;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("プロジェクト設定", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(BuildAndTest.Running))
            {
                bool allow = MofuRunSettings.AllowUnsupportedComponents;
                componentToggleStyle ??= new GUIStyle(EditorStyles.toggle) { wordWrap = true, fixedHeight = 0 };
                if (GUILayout.Toggle(allow, "未対応コンポーネント を MissingComponent として扱いビルド時に許容する", componentToggleStyle) != allow)
                    MofuRunSettings.AllowUnsupportedComponents = !allow;
                if (MofuRunSettings.AllowUnsupportedComponents)
                    EditorGUILayout.HelpBox("TestBuild と Upload で未対応コンポーネントを除外します。未対応の非破壊ツールの処理は反映されません。", MessageType.Warning);
            }
            bool enabled = MofuRunSettings.BuildOnSave;
            if (EditorGUILayout.ToggleLeft("シーン保存時に Build And Test", enabled) != enabled)
                MofuRunSettings.BuildOnSave = !enabled;
            var name = MofuRunSettings.SceneSaveName;
            var editedName = EditorGUILayout.DelayedTextField("シーンの出力名", name);
            if (editedName != name) MofuRunSettings.SceneSaveName = editedName.Trim();
            if (!MofuRunSettings.ValidName(MofuRunSettings.SceneSaveName))
                EditorGUILayout.HelpBox("フォルダーを含まないファイル名を指定してください。", MessageType.Warning);
            else
                EditorGUILayout.HelpBox($"シーン保存時と Main・Hierarchy からのビルド時に {MofuRunSettings.SceneSaveFile()} を上書きします。", MessageType.Info);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("実験的機能", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(upload?.IsUploading == true))
            {
                bool uploadEnabled = MofuRunSettings.UploadEnabled;
                if (EditorGUILayout.ToggleLeft("MofuRun Upload 機能の有効化", uploadEnabled) != uploadEnabled)
                {
                    if (uploadEnabled) MofuRunSettings.UploadEnabled = false;
                    else UploadConfirmationWindow.Open(this);
                    Repaint();
                }

                EditorGUILayout.LabelField("VRCSDK-CLI 実行パス（全プロジェクト共通）");
                var cliPath = MofuRunSettings.VrcSdkCliPath;
                using (new EditorGUILayout.HorizontalScope())
                {
                    var edited = EditorGUILayout.DelayedTextField(cliPath);
                    if (edited != cliPath) MofuRunSettings.VrcSdkCliPath = edited;
                    if (GUILayout.Button("参照…", GUILayout.Width(60)))
                    {
                        var directory = File.Exists(cliPath) ? Path.GetDirectoryName(cliPath) : "";
                        var file = EditorUtility.OpenFilePanel("VRCSDK-CLI を選択", directory, "");
                        if (!string.IsNullOrEmpty(file))
                        {
                            GUI.FocusControl(null);
                            MofuRunSettings.VrcSdkCliPath = file;
                        }
                    }
                }
                if (string.IsNullOrEmpty(cliPath))
                    EditorGUILayout.HelpBox("空欄の場合は PATH 上の VRCSDK-CLI を使用します。", MessageType.Info);
                else if (!Path.IsPathFullyQualified(cliPath) || !File.Exists(cliPath))
                    EditorGUILayout.HelpBox("VRCSDK-CLI の実行ファイルを絶対パスで指定してください。", MessageType.Warning);
            }
        }
    }
}
#endif
