using nadena.dev.ndmf;
using UnityEngine;

namespace Anatawa12.AvatarOptimizer
{
    internal class ObjectMappingContext : IExtensionContext
    {
        public ObjectMappingBuilder<PropertyInfo> MappingBuilder {get;private set;}
        public void OnActivate(BuildContext context) => MappingBuilder = new(context.AvatarRootObject);
        public void OnDeactivate(BuildContext context) => context.Scene.Mapping = MappingBuilder.BuildObjectMapping();
    }
    namespace API { internal enum VrmFirstPersonFlag { Auto, Both, ThirdPersonOnly, FirstPersonOnly } }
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
