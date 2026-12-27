using System.Linq;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDKBase.Validation.Performance.Stats;
using Anatawa12.AvatarOptimizer;

namespace VRC.SDKBase.Validation.Performance
{
    public enum AvatarPerformanceCategory
    {
        DownloadSize,UncompressedSize,PolyCount,AABB,SkinnedMeshCount,MeshCount,MaterialCount,
        PhysBoneComponentCount,PhysBoneTransformCount,PhysBoneColliderCount,PhysBoneCollisionCheckCount,
        ContactCount,AnimatorCount,BoneCount,LightCount,ParticleSystemCount,ParticleTotalCount,ParticleMaxMeshPolyCount,
        ParticleTrailsEnabled,ParticleCollisionEnabled,TrailRendererCount,LineRendererCount,ClothCount,ClothMaxVertices,
        PhysicsColliderCount,PhysicsRigidbodyCount,AudioSourceCount,TextureMegabytes,ConstraintsCount,ConstraintDepth,RaycastCount,ForwardedParametersCount,FaceTrackingOperations
    }
    public static class AvatarPerformance
    {
        // Counts derived from the built scene. No client performance rating is inferred.
        public static void CalculatePerformanceStats(string name,GameObject root,AvatarPerformanceStats stats,bool mobile)
        {
            var renderers=root.GetComponentsInChildren<Renderer>(true);
            var transforms=root.GetComponentsInChildren<Transform>(true);
            var bones=root.GetComponentsInChildren<VRCPhysBoneBase>(true);
            int Count<T>() where T:Component => root.GetComponentsInChildren<T>(true).Length;
            stats.polyCount=renderers.Where(r=>r.sharedMesh).Sum(r=>r.sharedMesh.parts.Sum(p=>
                p.topology==MeshTopology.Quads?p.indices.Length/2:p.indices.Length/3));
            stats.meshCount=Count<MeshRenderer>();
            stats.skinnedMeshCount=Count<SkinnedMeshRenderer>();
            stats.materialCount=renderers.Sum(r=>r.sharedMaterials.Length);
            stats.boneCount=renderers.OfType<SkinnedMeshRenderer>().SelectMany(r=>r.bones).Distinct().Count();
            stats.animatorCount=Count<Animator>();
            stats.contactCount=Count<ContactBase>();
            stats.raycastCount=Count<VRC.SDK3.Avatars.Components.VRCRaycast>();
            stats.lightCount=transforms.Count(t=>t.gameObject.Node.Light!=null);
            stats.constraintsCount=transforms.Sum(t=>t.gameObject.Node.Constraints.Count);
            stats.physBone.componentCount=bones.Length;
            stats.physBone.colliderCount=Count<VRCPhysBoneColliderBase>();
            stats.physBone.transformCount=bones.Sum(b=>b.GetAffectedTransforms().Count());
        }
    }
}
namespace VRC.SDKBase.Validation.Performance.Stats
{
    public class AvatarPerformanceStats
    {
        public AvatarPerformanceStats(bool mobile) {}
        public int? downloadSizeBytes,uncompressedSizeBytes,polyCount,meshCount,skinnedMeshCount,materialCount,contactCount,
            animatorCount,boneCount,lightCount,particleSystemCount,particleTotalCount,particleMaxMeshPolyCount,
            trailRendererCount,lineRendererCount,clothCount,clothMaxVertices,physicsColliderCount,physicsRigidbodyCount,
            audioSourceCount,constraintsCount,constraintDepth,raycastCount,forwardedParametersCount,faceTrackingOperations;
        public bool? particleTrailsEnabled,particleCollisionEnabled;
        public float? textureMegabytes;
        public Bounds? aabb;
        public class PhysBoneStats {public int? componentCount,transformCount,colliderCount,collisionCheckCount;}
        public PhysBoneStats physBone=new();
    }
}
