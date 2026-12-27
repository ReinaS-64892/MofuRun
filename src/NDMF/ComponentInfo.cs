using System.Linq;
using Anatawa12.AvatarOptimizer.API;
using nadena.dev.ndmf.runtime.components;
using UnityEngine;

namespace MofuRun;

// Platform configuration has already been synchronized when AAO runs.
// The markers are consumed at the end of the build. Let the optimizer
// distinguish their dependencies from those of arbitrary user scripts.
[ComponentInformation(typeof(NDMFAvatarRoot))]
[ComponentInformation(typeof(NDMFViewpoint))]
internal sealed class AvatarConfigInfo : ComponentInformation<Component>
{
    protected override void CollectDependency(Component component,ComponentDependencyCollector collector)
    {
        collector.MarkEntrypoint();
    }
}

[ComponentInformation(typeof(PortableBlendshapeVisemes))]
internal sealed class PortableVisemeInfo : ComponentInformation<PortableBlendshapeVisemes>
{
    protected override void CollectDependency(PortableBlendshapeVisemes component,ComponentDependencyCollector collector)
    {
        collector.MarkEntrypoint();
        collector.AddDependency(component.TargetRenderer).EvenIfDependantDisabled();
    }

    protected override void CollectMutations(PortableBlendshapeVisemes component,ComponentMutationsCollector collector)
    {
        if(component.TargetRenderer)
            collector.PreserveProperties(component.TargetRenderer,component.Shapes
                .Where(shape=>!string.IsNullOrEmpty(shape.Blendshape)).Select(shape=>"blendShape."+shape.Blendshape));
    }
}
