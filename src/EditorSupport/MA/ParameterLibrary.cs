// SPDX-License-Identifier: AGPL-3.0-or-later
#if !MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
using System;
using System.Collections.Generic;

namespace nadena.dev.modular_avatar.core.editor.SyncParameterSequence;

// MA's store binds File and Directory by unqualified name in this namespace.
// Keep its original serialization and lookup logic without giving a blueprint
// ID control of filesystem paths or sharing Library files between CLI runs.
internal sealed class ParameterLibrary : IDisposable
{
    [ThreadStatic] static Dictionary<string,string> current;
    readonly Dictionary<string,string> previous=current;
    internal static Dictionary<string,string> Files=>current??=new(StringComparer.Ordinal);
    internal ParameterLibrary()=>current=new(StringComparer.Ordinal);
    public void Dispose()=>current=previous;
}

internal static class File
{
    internal static bool Exists(string key)=>ParameterLibrary.Files.ContainsKey(key);
    internal static string ReadAllText(string key)=>ParameterLibrary.Files[key];
    internal static void WriteAllText(string key,string text)=>ParameterLibrary.Files[key]=text;
    internal static void AppendAllText(string key,string text,System.Text.Encoding encoding)=>
        WriteAllText(key,ParameterLibrary.Files.GetValueOrDefault(key)+text);
}

internal static class Directory
{
    internal static bool Exists(string path)=>true;
    internal static void CreateDirectory(string path){}
    internal static string GetCurrentDirectory()=>".";
}
#endif
