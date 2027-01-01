using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityEngine
{
    public partial class Component
    {
        public T GetComponentInChildren<T>(bool includeInactive=false) where T:Component =>
            gameObject.GetComponentInChildren<T>(includeInactive);
        public bool TryGetComponent(Type type,out Component component)
        {
            component=GetComponents(type).FirstOrDefault();
            return component;
        }
    }
    public partial class Light:Behaviour {}
    public partial class Camera:Behaviour
    {
        public RenderTexture targetTexture;
        public static System.Action<Camera> onPreCull,onPostRender;
    }
    public class FlareLayer:Behaviour {}
    public class RectTransform:Transform {}
    public class TerrainCollider:Collider {}
    public class SphereCollider:Collider {}
    public class MeshCollider:Collider {}
    public class CapsuleCollider:Collider {}
    public class WheelCollider:Collider {}
    public class SpringJoint:Joint {}
    public class FixedJoint:Joint {}
    public class ConfigurableJoint:Joint {}
    public class HingeJoint:Joint {}
    public class CharacterJoint:Joint {}
    public struct ClothSphereColliderPair {public SphereCollider first,second;}
    public partial class Cloth
    {
        [Serialization.FormerlySerializedAs("m_SphereColliders")]
        public ClothSphereColliderPair[] sphereColliders=[];
        [Serialization.FormerlySerializedAs("m_CapsuleColliders")]
        public CapsuleCollider[] capsuleColliders=[];
    }
    public class LineRenderer:Renderer
    {
        internal Vector3[] positions=[];
        public bool useWorldSpace=true,loop;
        public int positionCount=>positions.Length;
        public Vector3 GetPosition(int index)=>positions[index];
    }
    public class TrailRenderer:Renderer
    {
        public float time=5,minVertexDistance=.1f;
        public bool emitting=true,autodestruct;
    }
    public enum ParticleSystemRenderMode {Billboard,Stretch,HorizontalBillboard,VerticalBillboard,Mesh,None}
    public class ParticleSystemRenderer:Renderer
    {
        public Material trailMaterial
        {
            get=>sharedMaterials.ElementAtOrDefault(1);
            set
            {
                if(sharedMaterials.Length<2)Array.Resize(ref sharedMaterials,2);
                sharedMaterials[1]=value;
            }
        }
        internal Mesh[] particleMeshes=[];
        internal bool unresolvedMeshes;
        public ParticleSystemRenderMode renderMode;
        public Mesh mesh
        {
            get=>particleMeshes.FirstOrDefault();
            set {particleMeshes=value?[value]:[];unresolvedMeshes=false;}
        }
        public int meshCount=>particleMeshes.Length;
        public int GetMeshes(Mesh[] meshes)
        {
            int count=Math.Min(meshCount,meshes.Length);
            Array.Copy(particleMeshes,meshes,count);
            return count;
        }
    }
    public class SpriteRenderer:Renderer {}
    public enum ParticleSystemSimulationSpace {Local,World,Custom}
    public enum ParticleSystemCollisionType {Planes,World}
    public enum ParticleSystemShapeType
    {
        Sphere,SphereShell,Hemisphere,HemisphereShell,Cone,Box,Mesh,ConeShell,ConeVolume,ConeVolumeShell,
        Circle,CircleEdge,SingleSidedEdge,MeshRenderer,SkinnedMeshRenderer,BoxShell,BoxEdge,Donut,Rectangle,Sprite,SpriteRenderer
    }
    public partial class ParticleSystem
    {
        // A module obtained from a particle system is a handle. Edits made
        // through a local variable must affect the owning component.
        public sealed class MainModule
        {
            public ParticleSystemSimulationSpace simulationSpace;
            public Transform customSimulationSpace;
            public int maxParticles;
        }
        public struct TrailsModule { public bool enabled; }
        public sealed class ShapeModule
        {
            public bool enabled;
            public ParticleSystemShapeType shapeType;
            public float radius;
            public Mesh mesh;
            public MeshRenderer meshRenderer;
            public SkinnedMeshRenderer skinnedMeshRenderer;
            public SpriteRenderer spriteRenderer;
        }
        public sealed class EmissionModule
        {
            [SerializeField] internal float rate;
            [SerializeField] internal bool constantAssigned;
            public float rateOverTime
            {
                get => rate;
                set { rate = value; constantAssigned = true; }
            }
        }
        public struct CollisionModule
        {
            public bool enabled;
            public ParticleSystemCollisionType type;
            public Transform[] planes;
            public int planeCount=>planes?.Length??0;
            public Transform GetPlane(int i)=>planes[i];
        }
        public struct TriggerModule
        {
            public bool enabled;
            public Component[] colliders;
            public int colliderCount=>colliders?.Length??0;
            public Component GetCollider(int i)=>colliders[i];
        }
        public struct SubEmittersModule
        {
            public bool enabled;
            public ParticleSystem[] systems;
            public int subEmittersCount=>systems?.Length??0;
            public ParticleSystem GetSubEmitterSystem(int i)=>systems[i];
        }
        public struct LightsModule {public bool enabled; public Light light;}
        public MainModule main = new();
        public TrailsModule trails;
        public ShapeModule shape = new();
        public EmissionModule emission = new();
        public CollisionModule collision;
        public TriggerModule trigger;
        public SubEmittersModule subEmitters;
        public LightsModule lights;
    }
}
namespace UnityEngine
{
    public partial class GameObject
    {
        public T[] GetComponentsInParent<T>(bool includeInactive=false)
        {
            var result=new List<T>();
            for(var t=transform;t;t=t.parent)
                if(t==transform || includeInactive || t.gameObject.activeInHierarchy) result.AddRange(t.GetComponents<T>());
            return result.ToArray();
        }
    }
}
