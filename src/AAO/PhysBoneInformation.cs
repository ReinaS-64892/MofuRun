using System.Linq;
using VRC.Dynamics;
using Dependency = Anatawa12.AvatarOptimizer.GCComponentInfo.DependencyType;

namespace Anatawa12.AvatarOptimizer.APIInternal.VRCSDK;

static class VRCPhysBoneInformation
{
    internal static void AddDependencyInformation(GCComponentInfo entry,VRCPhysBoneBase pb,GCComponentInfoContext info)
    {
        entry.MarkHeavyBehaviour();
        if(!string.IsNullOrEmpty(pb.parameter)) entry.MarkEntrypoint();
        foreach(var transform in pb.GetAffectedTransforms())
        {
            entry.AddDependency(transform,Dependency.PhysBone);
            if (entry.Activeness != false) info.GetInfo(transform).AddDependency(pb,Dependency.ExternalNormal);
        }
        foreach(var collider in pb.colliders.Where(x=>x)) entry.AddDependency(collider);
    }
}
