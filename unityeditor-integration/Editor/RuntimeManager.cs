// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static MofuRun.Unity.Editor.RuntimeStore;

namespace MofuRun.Unity.Editor
{
    [InitializeOnLoad]
    internal static class RuntimeManager
    {
        const string Prefix = "net.rs64.mofurun.";
        const string Download = "https://dotnet.microsoft.com/download/dotnet/11.0";
        static UnityEditor.PackageManager.PackageInfo Package => UnityEditor.PackageManager.PackageInfo
            .FindForAssembly(typeof(RuntimeManager).Assembly);
        internal static string BundledFolder => Path.Combine(Package.resolvedPath, "Binary~", Target);
        static bool HasBundle => File.Exists(Executable(BundledFolder));
        static bool Bundled => HasBundle && Get("Bundled") != "false";
        static string Get(string name) => EditorUserSettings.GetConfigValue(Prefix + name) ?? "";
        static void Set(string name, string value)
        {
            EditorUserSettings.SetConfigValue(Prefix + name, value);
            Session = "";
            ServiceClient.Detach();
        }
        static string Session
        {
            // A package update can change the automatic channel across a domain reload.
            get => SessionState.GetBool(Prefix + "ActivePreview", false) == Preview
                ? SessionState.GetString(Prefix + "Active", "") : "";
            set
            {
                SessionState.SetBool(Prefix + "ActivePreview", Preview);
                SessionState.SetString(Prefix + "Active", value);
            }
        }
        static string Pin => Get("Pinned");
        static readonly string[] Channels = { "Auto", "Stable", "Preview" };
        static bool? packagePreview;
        static bool PackagePreview => packagePreview ??= IsPreviewPackage(Package?.version);
        internal static bool IsPreviewPackage(string version) => Valid(version) && Prerelease(version);
        internal static bool Preview => Get("Channel") switch
        {
            "Stable" => false,
            "Preview" => true,
            _ => PackagePreview
        };
        internal static bool UseService => Get("Service") != "false";
        static Release[] remote = Cached(), local = Local().ToArray();
        static readonly IComparer<string> Order = Comparer<string>.Create(Compare);
        static IEnumerable<Release> Versions => remote.Concat(local).GroupBy(r => r.version)
            .Select(g => g.First()).OrderByDescending(r => r.version, Order);
        static string Latest(IEnumerable<Release> releases) => releases.Where(r => Preview || !(r.preview || Prerelease(r.version)))
            .OrderByDescending(r => r.version, Order).FirstOrDefault()?.version ?? "";
        static string Selected => Pin != "" ? Pin : Session != "" ? Session : Latest(local);
        static string message = "", runtime = "";
        static bool busy, setup;
        static Task<Release[]> refresh;
        internal static event Action Changed;

        internal static async Task<string> ServerStatus()
        {
            bool bundled = Bundled;
            string version = bundled ? "同梱版" : Selected;
            string state = "非常駐設定";
            if (UseService)
            {
                var folder = bundled ? BundledFolder : Valid(version) ? Folder(version) : null;
                try
                {
                    state = folder != null && await ServiceClient.Running(folder) ? "起動中" : "起動していない";
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    state = "確認できません";
                }
            }
            return $"MofuRun Server : {state} : {(version == "" ? "未インストール" : version)}";
        }

        static RuntimeManager()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || Bundled || Pin != "" || Session != "" || local.Length == 0) return;
                _ = CheckAtStartup();
            };
        }

        static async Task CheckAtStartup()
        {
            try { await Refresh(false); }
            catch (Exception e) { message = "リリースを確認できませんでした。 " + e.Message; }
            Changed?.Invoke();
        }

        static async Task Refresh(bool force)
        {
            refresh ??= Fetch(force);
            try { remote = await refresh; }
            finally { refresh = null; }
        }

        static async void Run(Func<Task> task)
        {
            if (busy) return;
            busy = true;
            message = "処理中…";
            try { await task(); if (message == "処理中…") message = ""; }
            catch (Exception ex) { message = ex.Message; }
            finally { busy = false; Reload(); }
        }

        static void Reload()
        {
            local = Local().ToArray();
            Changed?.Invoke();
        }

        static string FindRuntime()
        {
            var roots = new List<string> { Environment.GetEnvironmentVariable("DOTNET_ROOT_" + Arch.ToUpperInvariant()),
                Environment.GetEnvironmentVariable("DOTNET_ROOT") };
            if (Windows) roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));
            else roots.AddRange(new[] { "/usr/local/share/dotnet", "/usr/share/dotnet", "/usr/lib/dotnet", "/opt/dotnet" });
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet"));
            roots.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
            foreach (var dir in roots.Distinct())
            {
                if (string.IsNullOrEmpty(dir) || !Path.IsPathFullyQualified(dir)) continue;
                var exe = Path.Combine(dir, Windows ? "dotnet.exe" : "dotnet");
                if (!File.Exists(exe)) continue;
                try
                {
                    using var process = Process.Start(new ProcessStartInfo(exe, "--list-runtimes --arch " + Arch)
                        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(5000)) { process.Kill(); continue; }
                    foreach (var line in output.Result.Split('\n'))
                    {
                        if (!line.StartsWith("Microsoft.NETCore.App 11.0.", StringComparison.Ordinal) ||
                            !Version.TryParse(line.Split(' ')[1], out _) || !line.Contains("[")) continue;
                        var folder = line.Substring(line.IndexOf('[') + 1).TrimEnd('\r', ']');
                        var root = Directory.GetParent(folder)?.Parent?.FullName;
                        if (root != null && File.Exists(Path.Combine(root, Windows ? "dotnet.exe" : "dotnet"))) return root;
                    }
                }
                catch (Exception e) when (e is IOException || e is System.ComponentModel.Win32Exception) { }
            }
            return "";
        }

        internal static void Configure(ProcessStartInfo info)
        {
            if (runtime == "") return;
            info.EnvironmentVariables["DOTNET_ROOT_" + Arch.ToUpperInvariant()] = runtime;
            info.EnvironmentVariables["DOTNET_ROOT"] = runtime;
        }

        static async Task InstallRuntime()
        {
            message = "WinGet で .NET Runtime 11 をインストール中…";
            Changed?.Invoke();
            try
            {
                var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft", "WindowsApps", "winget.exe");
                using var p = Process.Start(new ProcessStartInfo(winget,
                    "install --id Microsoft.DotNet.Runtime.11 --exact --source winget --architecture " + Arch)
                    { UseShellExecute = true });
                await Task.Run(() => p.WaitForExit());
                if (p.ExitCode != 0) throw new IOException("WinGet 終了コード " + p.ExitCode);
            }
            catch (Exception ex)
            {
                throw new IOException("WinGet を利用できませんでした。「自分で入れる」から導入してください。 " + ex.Message);
            }
            await Setup(false);
        }

        static async Task Setup(bool offer)
        {
            setup = true;
            message = ".NET Runtime 11 を確認中…";
            Changed?.Invoke();
            runtime = await Task.Run(FindRuntime);
            if (runtime == "")
            {
                message = ".NET Runtime 11 (" + Arch + ") を導入後、「再確認」を押してください。";
                if (offer && Windows)
                {
                    int choice = EditorUtility.DisplayDialogComplex(".NET Runtime 11 が必要です", message,
                        "いい感じに入れて", "あとで", "自分で入れる");
                    if (choice == 0) await InstallRuntime();
                    if (choice == 2) Application.OpenURL(Download);
                }
                else if (offer && EditorUtility.DisplayDialog(".NET Runtime 11 が必要です", message, "公式ダウンロードを開く", "あとで"))
                    Application.OpenURL(Download);
                return;
            }
            if (!Bundled && (Selected == "" || Installed(Selected) == null))
            {
                message = "リリースを確認中…";
                Changed?.Invoke();
                await Refresh(false);
                var v = Pin == "" ? Latest(remote) : Pin;
                var release = remote.FirstOrDefault(x => x.version == v);
                if (release == null) throw new IOException("利用できるリリースがありません。チャンネルまたは固定バージョンを確認してください。");
                message = "インストールするバージョンを選択してください。";
                Changed?.Invoke();
                if (!EditorUtility.DisplayDialog("MofuRun のセットアップ",
                    $"MofuRun 本体をダウンロードしますか？\n\n{v}  ({(release.preview ? "Preview" : "Stable")})  {Rid}\n{release.Archive.size / 1048576.0:F1} MiB",
                    "ダウンロード", "あとで")) return;
                await DownloadRelease(release);
                Session = v;
            }
            setup = false;
            message = "セットアップ完了";
        }

        static async Task DownloadRelease(Release r)
        {
            message = $"MofuRun {r.version} をインストール中…";
            Changed?.Invoke();
            await Install(r);
            message = $"MofuRun {r.version} をインストールしました。";
            Reload();
        }

        internal static async Task<string> Resolve()
        {
            Reload();
            if (!Bundled && Pin == "" && Session != "" && Installed(Session) == null) Session = "";
            if (busy) throw new IOException("MofuRun の設定処理が完了してから再実行してください。");
            busy = true;
            try
            {
                if (runtime == "" || !Directory.Exists(runtime)) runtime = await Task.Run(FindRuntime);
                if (runtime == "" || (!Bundled && (Selected == "" || Installed(Selected) == null)))
                {
                    if (Application.isBatchMode) throw new IOException(".NET Runtime 11 と MofuRun 本体を確認してください。");
                    MofuRunWindow.Open();
                    await Setup(true);
                    if (setup) throw new OperationCanceledException(message);
                }
                if (Bundled) return BundledFolder;
                if (Session == "" && Pin == "")
                {
                    try
                    {
                        await Refresh(false);
                        var latest = Latest(Versions);
                        if (latest != "" && Installed(latest) == null)
                            await DownloadRelease(remote.First(x => x.version == latest));
                    }
                    catch (Exception e) { message = "更新できないためインストール済みの版を使います。 " + e.Message; }
                }
                var version = Selected;
                if (version == "" || Installed(version) == null) throw new IOException("固定バージョンをインストールしてください。");
                Session = version;
                return Folder(version);
            }
            catch (Exception ex) { message = ex.Message; throw; }
            finally { busy = false; Reload(); }
        }

        internal static void Draw()
        {
            EditorGUILayout.LabelField("MofuRun 本体  /  プロジェクト設定", EditorStyles.boldLabel);
            if (message != "") EditorGUILayout.HelpBox(message, MessageType.Info);
            using var disabled = new EditorGUI.DisabledScope(busy || BuildAndTest.Running);
            if (runtime != "") EditorGUILayout.LabelField(".NET 11  /  " + Arch, runtime);
            if (setup && runtime == "")
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("自分で入れる")) Application.OpenURL(Download);
                    if (Windows && GUILayout.Button("いい感じに入れて")) Run(InstallRuntime);
                    if (GUILayout.Button("再確認")) Run(() => Setup(false));
                }
            }
            if (HasBundle && EditorGUILayout.ToggleLeft("同梱の開発版を使用", Bundled) != Bundled)
                Set("Bundled", Bundled ? "false" : "true");
            var current = Selected;
            EditorGUILayout.LabelField("使用バージョン", Bundled ? "開発版" : current == "" ? "未インストール" : current);
            if (!Bundled)
            {
                int channel = Math.Max(0, Array.IndexOf(Channels, Get("Channel")));
                var automatic = PackagePreview ? "自動（Preview）" : "自動（Stable）";
                int chosenChannel = EditorGUILayout.Popup("チャンネル", channel, new[] { automatic, "Stable", "Preview" });
                if (chosenChannel != channel) Set("Channel", Channels[chosenChannel]);
                using (new EditorGUI.DisabledScope(current == "" && !Versions.Any()))
                    if (EditorGUILayout.ToggleLeft("最新バージョンを自動で使用", Pin == "") != (Pin == ""))
                        Set("Pinned", Pin == "" ? (current == "" ? Versions.First().version : current) : "");
                if (Pin != "")
                {
                    var options = Versions.Select(r => r.version).Append(Pin).Distinct().ToArray();
                    var chosen = options[EditorGUILayout.Popup("固定バージョン", Array.IndexOf(options, Pin), options)];
                    if (chosen != Pin) Set("Pinned", chosen);
                }
            }
            if (EditorGUILayout.ToggleLeft("常駐サービスを使用", UseService) != UseService)
                Set("Service", UseService ? "false" : "true");
            if (UseService && (Bundled || current != "") && GUILayout.Button("サービスを停止（次回ビルド時に再起動）"))
                Run(async () => { await ServiceClient.Stop(Bundled ? BundledFolder : Folder(current)); message = "停止しました。"; });
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("インストール管理  /  ユーザー共通", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("セットアップ")) Run(() => Setup(true));
                if (GUILayout.Button("更新を確認")) Run(async () => { await Refresh(true); message = "リリース一覧を更新しました。"; });
                if (GUILayout.Button("フォルダーを開く"))
                {
                    var folder = Directory.CreateDirectory(Root);
                    Application.OpenURL(new Uri(folder.FullName).AbsoluteUri);
                }
            }
            foreach (var r in Versions.ToArray())
            {
                var installed = local.FirstOrDefault(l => l.version == r.version);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{r.version}   {(r.preview ? "Preview" : "Stable")}");
                    if (installed == null)
                    {
                        if (GUILayout.Button("インストール", GUILayout.Width(116))) Run(async () =>
                        {
                            runtime = await Task.Run(FindRuntime);
                            if (runtime == "")
                            {
                                setup = true;
                                message = ".NET Runtime 11 (" + Arch + ") を導入してください。";
                                return;
                            }
                            await DownloadRelease(r);
                        });
                    }
                    else
                    {
                        GUILayout.Label($"{installed.bytes / 1048576.0:F1} MiB");
                        if (!Bundled && current == r.version) GUILayout.Label("選択中");
                        if (GUILayout.Button("削除", GUILayout.Width(64)) &&
                            EditorUtility.DisplayDialog("MofuRun " + r.version, "全プロジェクト共通の本体を削除しますか？", "削除", "キャンセル"))
                            Run(async () =>
                            {
                                using var guard = Lock(r.version);
                                var path = Folder(r.version);
                                if (await ServiceClient.Running(path)) throw new IOException("サービスが使用中です。");
                                Directory.Delete(path, true);
                                if (Session == r.version) Session = "";
                            });
                    }
                }
            }
            EditorGUILayout.LabelField($"合計使用容量  {local.Sum(r => r.bytes) / 1048576.0:F1} MiB");
            EditorGUILayout.Space();
        }
    }
}
#endif
