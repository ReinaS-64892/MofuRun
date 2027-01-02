// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;

namespace lilToon;

// lilConstants reads the version metadata through two types in the inspector.
public static class lilToonInspector
{
    public sealed class lilToonVersion
    {
        public string version;
        public object semver;
    }
}

public static class lilDirectoryManager
{
    [ThreadStatic] internal static string BuildDirectory;
    public static string GetShaderSettingPath()=>Path.Combine(BuildDirectory,"settings.json");
    public static string GetSettingLockPath()=>Path.Combine(BuildDirectory,"locked.json");
    public static string GetShaderFolderPath()=>Path.Combine(BuildDirectory,"Shader");
    public static string GetBaseShaderFolderPath()=>Path.Combine(BuildDirectory,"BaseShaderResources");
    public static string[] FindAssetsPath(string filter,string[] folders=null)=>throw new NotSupportedException("Project-wide lilToon asset search");
    public static T[] FindAssets<T>(string filter)=>throw new NotSupportedException("Project-wide lilToon asset search");
    public static string GetPackageJsonPath() => Path.Combine(AppContext.BaseDirectory, "lilToon", "package.json");
}

public sealed class lilToonPreset : UnityEngine.ScriptableObject { }
public sealed class lilEditorParameters
{
    public static readonly lilEditorParameters instance=new();
    public string modifiedShaders="";
    public bool forceOptimize;
}
public static class lilShaderAPI
{
    public static bool IsTextureLimitedAPI()=>false; // D3D11
}
