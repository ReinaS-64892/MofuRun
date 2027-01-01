using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine.Animations;
using VRC.SDK3.Avatars.Components;
using VRC.Dynamics.ManagedTypes;
using static VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDKBase.Validation.Performance.Stats;

namespace VRC.SDKBase.Validation.Performance
{
    public enum PerformanceRating { None, Excellent, Good, Medium, Poor, VeryPoor }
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
        // AAO uses changes in these counts, not a client rating.
        // https://creators.vrchat.com/avatars/avatar-performance-ranking-system/
        public static void CalculatePerformanceStats(string name,GameObject root,AvatarPerformanceStats stats,bool mobile)
        {
            T[] All<T>() where T:Component => root.GetComponentsInChildren<T>(true);
            var renderers=All<Renderer>();
            var particles=All<ParticleSystem>();
            var transforms=All<Transform>();
            var cloth=All<Cloth>();
            var skinned=renderers.OfType<SkinnedMeshRenderer>().ToArray();
            var geometry=renderers.Where(r=>r is MeshRenderer or SkinnedMeshRenderer)
                .Select(r=>(renderer:r,mesh:r is MeshRenderer?r.GetComponent<MeshFilter>()?.sharedMesh:r.sharedMesh))
                .Where(pair=>pair.mesh).ToArray();
            stats.polyCount=geometry.Sum(pair=>Triangles(pair.mesh));
            stats.aabb=null;
            foreach(var (renderer,_) in geometry)
            {
                var box=renderer.bounds;
                if(stats.aabb is {} total)
                {
                    total.Encapsulate(box);
                    box=total;
                }
                stats.aabb=box;
            }
            stats.meshCount=renderers.OfType<MeshRenderer>().Count();
            stats.skinnedMeshCount=skinned.Length;
            stats.materialCount=renderers.Sum(r=>r.sharedMaterials.Length);
            stats.boneCount=skinned.SelectMany(r=>r.bones).Where(b=>b).Distinct().Count();
            stats.animatorCount=Math.Max(1,All<Animator>().Length);
            stats.contactCount=All<ContactBase>().Count(c=>c is not ContactReceiver {localOnly:true});
            stats.raycastCount=All<VRCRaycast>().Length;
            stats.lightCount=transforms.Count(t=>t.gameObject.Node.Light!=null || t.GetComponent<Light>());
            stats.audioSourceCount=All<AudioSource>().Length;
            stats.particleSystemCount=particles.Length;
            stats.particleTotalCount=particles.Sum(p=>p.main.maxParticles);
            stats.particleMaxMeshPolyCount=ParticleTriangles(particles);
            stats.particleTrailsEnabled=particles.Any(p=>p.trails.enabled);
            stats.particleCollisionEnabled=particles.Any(p=>p.collision.enabled);
            stats.lineRendererCount=renderers.OfType<LineRenderer>().Count();
            stats.trailRendererCount=renderers.OfType<TrailRenderer>().Count();
            stats.physicsColliderCount=All<Collider>().Length;
            stats.physicsRigidbodyCount=All<Rigidbody>().Length;
            stats.clothCount=cloth.Length;
            stats.clothMaxVertices=cloth.Select(c=>c.GetComponent<SkinnedMeshRenderer>()?.sharedMesh?.vertexCount??0)
                .DefaultIfEmpty().Max();
            // Size of the distinct decoded images in this host, including mip levels.
            stats.textureMegabytes=renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m)
                .SelectMany(m=>m.textures.Values).Where(t=>t).Distinct().Sum(t=>t.pixels?.LongLength??0)*4f/(1024*1024);

            var constraints=All<VRCConstraintBase>();
            int native=All<Constraint>().Length;
            stats.constraintsCount=native+constraints.Length;
            stats.constraintDepth=native==0?ConstraintDepth(constraints):null;
            CountPhysBones(All<VRCPhysBoneBase>(),All<VRCPhysBoneColliderBase>(),stats.physBone);
            CountFacialTracking(root.GetComponent<VRCAvatarDescriptor>(),stats);
        }

        static int Triangles(Mesh mesh)=>mesh.parts.Sum(p=>p.topology switch
        {
            MeshTopology.Quads=>p.indices.Length/2,MeshTopology.Triangles=>p.indices.Length/3,_=>0
        });

        // Estimate the upper bound over mesh selection slots. An unknown
        // external mesh cannot be assigned a reliable triangle count.
        static int? ParticleTriangles(ParticleSystem[] systems)
        {
            long total=0;
            foreach(var system in systems)
            {
                var renderer=system.GetComponent<ParticleSystemRenderer>();
                if(!renderer || renderer.renderMode!=ParticleSystemRenderMode.Mesh)continue;
                if(renderer.unresolvedMeshes)return null;
                int largest=renderer.particleMeshes.Where(m=>m).Select(Triangles).DefaultIfEmpty().Max();
                total+=(long)largest*system.main.maxParticles;
                if(total is <0 or >int.MaxValue)return null;
            }
            return (int)total;
        }

        static void CountPhysBones(VRCPhysBoneBase[] bones,VRCPhysBoneColliderBase[] colliders,
            AvatarPerformanceStats.PhysBoneStats result)
        {
            result.componentCount=bones.Length;
            result.colliderCount=colliders.Length;
            var globals=colliders.Where(c=>c.globalCollision==VRCPhysBoneBase.AdvancedBool.True ||
                c.globalCollision==VRCPhysBoneBase.AdvancedBool.Other && c.globalCollisionAllowSelf).ToArray();
            var roots=bones.ToLookup(b=>b.GetRootTransform());
            int total=0,checks=0;
            foreach(var bone in bones)
            {
                var ignored=new HashSet<Transform>(bone.ignoreTransforms);
                if(bone.ignoreOtherPhysBones)
                    foreach(var root in roots)
                        if(root.Key!=bone.GetRootTransform()) ignored.Add(root.Key);
                int count=MofuRun.EditorPackages.Current.CountAffectedTransforms(bone,ignored);
                total+=count;
                checks+=count*bone.colliders.Where(c=>c)
                    .Union(globals.Where(c=>!c.globalIgnoredPhysBones.Contains(bone))).Count();
            }
            result.transformCount=total;
            result.collisionCheckCount=checks;
        }

        // Longest chain in the constraint dependency graph. A mixed native
        // graph or a cycle has no reliable build-time depth.
        static int? ConstraintDepth(VRCConstraintBase[] constraints)
        {
            var targets=constraints.ToLookup(c=>c.TargetTransform?c.TargetTransform:c.transform);
            var degrees=new Dictionary<VRCConstraintBase,int>();
            var dependants=new Dictionary<VRCConstraintBase,List<VRCConstraintBase>>();
            var ready=new Queue<(VRCConstraintBase,int)>();
            foreach(var constraint in constraints)
            {
                var sources=constraint.Sources.Select(s=>s.SourceTransform);
                if(constraint is VRCWorldUpConstraintBase world) sources=sources.Append(world.WorldUpTransform);
                var dependencies=new HashSet<VRCConstraintBase>();
                foreach(var source in sources)
                    for(var t=source;t;t=t.parent) dependencies.UnionWith(targets[t]);
                degrees[constraint]=dependencies.Count;
                if(dependencies.Count==0)ready.Enqueue((constraint,1));
                foreach(var dep in dependencies)
                {
                    if(!dependants.TryGetValue(dep,out var users))dependants.Add(dep,users=new());
                    users.Add(constraint);
                }
            }
            int maximum=0,visited=0;
            while(ready.TryDequeue(out var node))
            {
                visited++;
                maximum=node.Item2;
                if(!dependants.TryGetValue(node.Item1,out var users))continue;
                foreach(var next in users)
                    if(--degrees[next]==0)ready.Enqueue((next,maximum+1));
            }
            return visited==constraints.Length?maximum:null;
        }

        // Token counts only. The expressions are never evaluated.
        static readonly Regex ExpressionToken=new(@"[A-Za-z_][A-Za-z_0-9]*|[+*/-]", RegexOptions.NonBacktracking);
        static void CountFacialTracking(VRCAvatarDescriptor avatar,AvatarPerformanceStats stats)
        {
            stats.forwardedParametersCount=stats.faceTrackingOperations=0;
            if(!avatar || !avatar.enableFaceTracking)return;
            var behaviours=avatar.faceTrackingParameterBehaviors.Where(b=>b!=null).ToArray();
            stats.forwardedParametersCount=behaviours.Where(b=>b.targetMode==ParameterBehaviorTargetMode.ForwardToAnimator)
                .Select(b=>b.outputParameterName).Where(n=>!string.IsNullOrEmpty(n)).Distinct().Count();
            var shapes=avatar.faceTrackingMeshes.Where(r=>r && r.sharedMesh)
                .SelectMany(r=>r.sharedMesh.Shapes.Select(s=>s.Name)).ToLookup(n=>n);
            int mappings=avatar.faceTrackingBlendshapesSetList.Where(s=>s!=null)
                .SelectMany(s=>s.faceTrackingBlendshapeNames.Concat(s.visemeBlendshapeNames))
                .Where(n=>!string.IsNullOrEmpty(n)).Sum(n=>shapes[n].Count());
            stats.faceTrackingOperations=mappings+behaviours.Sum(b=>b.combineMode==ParameterBehaviorCombineMode.Custom?
                ExpressionToken.Count(b.customExpression??""):b.inputTrackingKeys.Length);
        }
    }
}
namespace VRC.SDKBase.Validation.Performance.Stats
{
    public class AvatarPerformanceStats
    {
        public AvatarPerformanceStats(bool mobile) {}
        public void CalculateAllPerformanceRatings(bool mobile) =>
            throw new NotSupportedException("VRChat SDK performance ratings are unavailable in headless builds.");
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
