// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;

namespace MofuRun.Unity.Editor
{
    internal static class MofuRunSettings
    {
        const string PathKey = "net.rs64.mofurun.AvatarPath";
        const string CliPathKey = "net.rs64.mofurun.VrcSdkCliPath";
        const string SaveKey = "net.rs64.mofurun.BuildOnSave";
        const string UnsupportedKey = "net.rs64.mofurun.AllowUnsupportedComponents";
        const string UploadKey = "net.rs64.mofurun.UploadEnabled";
        const string NameKey = "net.rs64.mofurun.SceneSaveName";
        internal const string DefaultName = "00-MFR-TestBuild";

        internal static string SceneSaveName
        {
            get
            {
                var name = EditorUserSettings.GetConfigValue(NameKey);
                return string.IsNullOrWhiteSpace(name) ? DefaultName : name;
            }
            set => EditorUserSettings.SetConfigValue(NameKey, value);
        }

        internal static bool ValidName(string name) =>
            name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
            !name.Contains('\\') && !name.Contains('/');

        internal static string SceneSaveFile()
        {
            var name = SceneSaveName.Trim();
            if (!ValidName(name)) throw new ArgumentException("シーンの出力名にはファイル名だけを指定してください。");
            return name.EndsWith(".vrca", StringComparison.OrdinalIgnoreCase) ? name : name + ".vrca";
        }

        internal static string AvatarPath
        {
            get => EditorPrefs.GetString(PathKey, "");
            set
            {
                if (string.IsNullOrWhiteSpace(value)) EditorPrefs.DeleteKey(PathKey);
                else EditorPrefs.SetString(PathKey, value);
            }
        }

        internal static string VrcSdkCliPath
        {
            get => EditorPrefs.GetString(CliPathKey, "");
            set
            {
                if (string.IsNullOrWhiteSpace(value)) EditorPrefs.DeleteKey(CliPathKey);
                else EditorPrefs.SetString(CliPathKey, value);
            }
        }

        internal static bool AllowUnsupportedComponents
        {
            get => !bool.TryParse(EditorUserSettings.GetConfigValue(UnsupportedKey), out var enabled) || enabled;
            set => EditorUserSettings.SetConfigValue(UnsupportedKey, value.ToString());
        }

        internal static bool UploadEnabled
        {
            get => bool.TryParse(EditorUserSettings.GetConfigValue(UploadKey), out var enabled) && enabled;
            set => EditorUserSettings.SetConfigValue(UploadKey, value.ToString());
        }

        internal static bool BuildOnSave
        {
            get => !bool.TryParse(EditorUserSettings.GetConfigValue(SaveKey), out var enabled) || enabled;
            set => EditorUserSettings.SetConfigValue(SaveKey, value.ToString());
        }
    }
}
#endif
