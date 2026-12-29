#if !MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
using nadena.dev.modular_avatar.core.editor.SyncParameterSequence;

namespace nadena.dev.modular_avatar.test.SyncParameterSequence;

// The upstream fixture removes the registry entry in TearDown.
internal static class File
{
    internal static bool Exists(string key)=>ParameterLibrary.Files.ContainsKey(key);
    internal static void Delete(string key)=>ParameterLibrary.Files.Remove(key);
}
#endif
