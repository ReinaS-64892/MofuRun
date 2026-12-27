using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MofuRun
{
    internal static class PrefabCollections
    {
        // AAO's set runtime looks up its editor counterpart by assembly
        // name. Both are compiled into the same assembly in this profile.
        [ModuleInitializer]
        internal static void Register()
        {
            const string name="com.anatawa12.avatar-optimizer.internal.prefab-safe-set.editor";
            AppDomain.CurrentDomain.AssemblyResolve+=(_,args)=>
                new AssemblyName(args.Name).Name==name?typeof(PrefabCollections).Assembly:null;
        }
    }
}
