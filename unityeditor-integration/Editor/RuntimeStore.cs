// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace MofuRun.Unity.Editor
{
    internal static class RuntimeStore
    {
        const string Repo = "ReinaS-64892/MofuRun";
        const string Releases = "https://github.com/" + Repo + "/releases/download/";
        internal const int Protocol = 1;
        internal static readonly bool Windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        internal static readonly bool Mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        internal static readonly string Arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        internal static readonly string Rid = (Windows ? "win-" : Mac ? "osx-" : "linux-") + Arch;
        internal static readonly string Target = (Windows ? "Win" : Mac ? "Mac" : "Linux") + (Arch == "arm64" ? "-Arm64" : "-x86_64");
        internal static readonly string Root = Path.Combine(DataHome(), "MofuRun");
        internal static string Executable(string folder) => Path.Combine(folder, Windows ? "MofuRun.exe" : "MofuRun");
        internal static string Compiler(string folder) => Path.Combine(folder, Windows ? "mofurun-shader.exe" : "mofurun-shader");
        static readonly HttpClient Client = CreateClient(TimeSpan.FromMinutes(5));
        static readonly HttpClient Metadata = CreateClient(TimeSpan.FromSeconds(15));

        static string DataHome()
        {
            if (Windows) return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Mac) return Path.Combine(home, "Library", "Application Support");
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            return !string.IsNullOrEmpty(xdg) && Path.IsPathFullyQualified(xdg) ? xdg : Path.Combine(home, ".local", "share");
        }

        static HttpClient CreateClient(TimeSpan timeout)
        {
            var client = new HttpClient { Timeout = timeout };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MofuRun-UnityIntegration/1");
            return client;
        }

#pragma warning disable CS0649
        [Serializable] internal class Asset { public string file, rid, sha256, name; public long size; }
        [Serializable] internal class Release
        {
            public string version, commit, rid;
            public int schema, serviceProtocol;
            public Asset[] assets;
            public bool preview;
            internal string Tag => CliPrefix + version;
            public long bytes;
            internal Asset Archive => assets?.FirstOrDefault(x => x.rid == Rid);
            internal bool Compatible => schema == 1 && serviceProtocol == Protocol && Valid(version) &&
                Regex.IsMatch(commit ?? "", "^[a-f0-9]{40}$");
        }
        [Serializable] class Entry { public string tag_name; public bool draft, prerelease; public Asset[] assets; }
        [Serializable] class Page { public Entry[] items; }
        [Serializable] class Catalog { public Release[] releases; }
#pragma warning restore CS0649

        const string CliPrefix = "cli-v";
        internal static string CliVersion(string tag)
        {
            if (tag?.StartsWith(CliPrefix, StringComparison.Ordinal) != true) return null;
            var version = tag.Substring(CliPrefix.Length);
            return Valid(version) ? version : null;
        }

        const string Number = @"(0|[1-9][0-9]*)";
        const string Pre = @"(0|[1-9][0-9]*|[0-9]*[a-zA-Z-][a-zA-Z0-9-]*)";
        internal static bool Valid(string version) => version != null && version.Length < 100 &&
            Regex.IsMatch(version, $@"\A{Number}\.{Number}\.{Number}(-{Pre}(\.{Pre})*)?(\+[a-zA-Z0-9-]+(\.[a-zA-Z0-9-]+)*)?\z");

        internal static bool Prerelease(string version) => version.Split('+')[0].Contains("-");

        internal static int Compare(string left, string right)
        {
            var a = left.Split('+')[0].Split(new[] { '-' }, 2);
            var b = right.Split('+')[0].Split(new[] { '-' }, 2);
            int result = CompareIdentifiers(a[0].Split('.'), b[0].Split('.'));
            if (result != 0 || a.Length == 1 || b.Length == 1) return result != 0 ? result : b.Length.CompareTo(a.Length);
            return CompareIdentifiers(a[1].Split('.'), b[1].Split('.'));
        }

        static int CompareIdentifiers(string[] x, string[] y)
        {
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                bool xn = x[i].All(char.IsDigit), yn = y[i].All(char.IsDigit);
                if (xn != yn) return xn ? -1 : 1;
                if (xn && x[i].Length != y[i].Length) return x[i].Length.CompareTo(y[i].Length);
                int result = string.CompareOrdinal(x[i], y[i]);
                if (result != 0) return result;
            }
            return x.Length.CompareTo(y.Length);
        }

        internal static string Folder(string version)
        {
            if (!Valid(version)) throw new InvalidDataException("不正なバージョンです。");
            return Path.Combine(Root, "versions", version, Rid);
        }

        internal static Release Installed(string version)
        {
            var folder = Folder(version);
            if (!File.Exists(Executable(folder)) || !File.Exists(Compiler(folder))) return null;
            var m = Read<Release>(Path.Combine(folder, "manifest.json"));
            return m != null && m.Compatible && m.version == version && m.rid == Rid ? m : null;
        }

        internal static IEnumerable<Release> Local()
        {
            var versions = Path.Combine(Root, "versions");
            if (!Directory.Exists(versions)) yield break;
            foreach (var folder in Directory.GetDirectories(versions))
            {
                var v = Path.GetFileName(folder);
                if (Valid(v) && Installed(v) is Release r) yield return r;
            }
        }

        static T Read<T>(string path) where T : class
        {
            try { return JsonUtility.FromJson<T>(File.ReadAllText(path)); }
            catch (Exception e) when (e is IOException || e is ArgumentException) { return null; }
        }

        static string Cache => Path.Combine(Root, "releases.json");
        internal static Release[] Cached() => Read<Catalog>(Cache)?.releases?.Where(r => r != null &&
            r.Compatible && r.Archive != null).ToArray() ?? Array.Empty<Release>();

        internal static async Task<Release[]> Fetch(bool force)
        {
            var cached = Cached();
            if (!force && cached.Length > 0 && DateTime.UtcNow - File.GetLastWriteTimeUtc(Cache) < TimeSpan.FromHours(6))
                return cached;
            var found = new List<Release>();
            for (int page = 1; ; page++)
            {
                var json = await Metadata.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=100&page={page}");
                var entries = JsonUtility.FromJson<Page>("{\"items\":" + json + "}").items;
                foreach (var entry in entries)
                {
                    var tag = entry.tag_name;
                    if (entry.draft || entry.assets?.Any(x => x.name == "manifest.json") != true) continue;
                    var version = CliVersion(tag);
                    if (version == null || found.Any(x => x.version == version)) continue;
                    var r = cached.FirstOrDefault(x => x.version == version);
                    if (r == null || force)
                        r = JsonUtility.FromJson<Release>(await Metadata.GetStringAsync(Releases + Uri.EscapeDataString(tag) + "/manifest.json"));
                    if (r == null || !r.Compatible || r.version != version || r.Archive == null) continue;
                    r.preview = entry.prerelease || Prerelease(version);
                    found.Add(r);
                }
                if (entries.Length < 100) break;
            }
            Directory.CreateDirectory(Root);
            var result = found.ToArray();
            var temp = Cache + "." + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, JsonUtility.ToJson(new Catalog { releases = result }));
            try
            {
                if (File.Exists(Cache)) File.Replace(temp, Cache, null);
                else File.Move(temp, Cache);
            }
            finally { File.Delete(temp); }
            return result;
        }

        // Serialize installation, deletion and process launch across Editors.
        internal static FileStream Lock(string version)
        {
            var dir = Directory.CreateDirectory(Path.GetDirectoryName(Folder(version)));
            var file = File.Open(Path.Combine(dir.FullName, Rid + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            try { file.Lock(0, 1); return file; }
            catch { file.Dispose(); throw; }
        }

        [DllImport("libc", SetLastError = true)]
        static extern int chmod(string path, uint mode);

        internal static async Task Install(Release release)
        {
            var v = release.version;
            var asset = release.Archive;
            if (!release.Compatible || asset == null || asset.file != $"MofuRun-{v}-{Rid}.zip" ||
                asset.size <= 0 || string.IsNullOrEmpty(asset.sha256)) throw new InvalidDataException("Invalid release manifest");
            using var guard = Lock(v);
            if (Installed(v) != null) return;
            string folder = Folder(v);
            var stage = folder + "." + Guid.NewGuid().ToString("N");
            var zip = stage + ".zip";
            try
            {
                using (var timeout = new System.Threading.CancellationTokenSource(Client.Timeout))
                using (var response = await Client.GetAsync(Releases + Uri.EscapeDataString(release.Tag) + "/" + Uri.EscapeDataString(asset.file), HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                {
                    response.EnsureSuccessStatusCode();
                    using var file = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                    using var content = await response.Content.ReadAsStreamAsync();
                    await content.CopyToAsync(file, 81920, timeout.Token);
                }
                await Task.Run(() => Extract(release, zip, stage));
                Directory.Move(stage, folder);
            }
            finally
            {
                File.Delete(zip);
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }

        internal static void Extract(Release release, string zip, string stage)
        {
            var asset = release.Archive;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(zip))
                if (stream.Length != asset.size || !string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                    asset.sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP の SHA-256 またはサイズが一致しません。");
            Directory.CreateDirectory(stage);
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.Contains("\\") || entry.FullName.Contains(":") ||
                        entry.FullName.Split('/').Any(p => p == "" || p == "." || p == ".."))
                        throw new InvalidDataException("Invalid ZIP path");
                    string path = Path.Combine(stage, entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    entry.ExtractToFile(path);
                }
            var m = Read<Release>(Path.Combine(stage, "manifest.json"));
            if (m == null || !m.Compatible || m.version != release.version || m.commit != release.commit || m.rid != Rid)
                throw new InvalidDataException("ZIP 内のバージョンが一致しません。");
            foreach (var path in new[] { Executable(stage), Compiler(stage) })
                if (!File.Exists(path) || (!Windows && chmod(path, 493) != 0)) throw new IOException(path);
            // Earlier CLI releases have no Metal tools.
            if (!Windows && Directory.Exists(Path.Combine(stage, "metal")))
                foreach (var tool in new[] { "glslang", "spirv-opt", "spirv-cross" })
                {
                    string path = Path.Combine(stage, "metal", tool);
                    if (!File.Exists(path) || chmod(path, 493) != 0) throw new IOException(path);
                }
            m.preview = release.preview;
            m.bytes = Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length);
            File.WriteAllText(Path.Combine(stage, "manifest.json"), JsonUtility.ToJson(m));
        }
    }
}
#endif
