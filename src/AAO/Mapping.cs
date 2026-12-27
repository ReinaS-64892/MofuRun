using nadena.dev.ndmf;
using UnityEngine;

namespace Anatawa12.AvatarOptimizer
{
    namespace APIInternal { internal static class SkinnedMeshRendererInformation
    {
        internal static void AddDependencyInformation(GCComponentInfo entry, Processors.SkinnedMeshes.MeshInfo2 mesh)
        {
            entry.MarkEntrypoint();
            entry.AddDependency(mesh.RootBone);
            entry.AddDependency(mesh.SourceRenderer.probeAnchor);
            foreach (var bone in mesh.Bones) entry.AddDependency(bone.Transform, GCComponentInfo.DependencyType.Bone);
        }
    } }
}
