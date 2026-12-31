// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using UnityEditor;

namespace MofuRun.Unity.Editor
{
    internal static class MofuRunSettings
    {
        const string PathKey = "net.rs64.mofurun.AvatarPath";
        const string SaveKey = "net.rs64.mofurun.BuildOnSave";

        internal static string AvatarPath
        {
            get => EditorPrefs.GetString(PathKey, "");
            set
            {
                if (string.IsNullOrWhiteSpace(value)) EditorPrefs.DeleteKey(PathKey);
                else EditorPrefs.SetString(PathKey, value);
            }
        }

        internal static bool BuildOnSave
        {
            get => !bool.TryParse(EditorUserSettings.GetConfigValue(SaveKey), out var enabled) || enabled;
            set => EditorUserSettings.SetConfigValue(SaveKey, value.ToString());
        }
    }
}
#endif
