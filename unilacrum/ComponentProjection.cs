using System;

namespace Unilacrum.AssetBundle;

// The prefab importer handles only a subset of the writer's classes.
// Expose the same layouts to project components created by build passes.
internal sealed partial class ComponentLayout
{
    internal static ComponentLayout ManagedLayout(string name) =>
        Layouts.TryGetValue(name,out var layout) && layout.Managed ? layout :
            throw new NotSupportedException($"No managed layout for {name}");
}
