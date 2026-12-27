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
    public class Light:Behaviour {}
    public class Camera:Behaviour {}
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
        public ClothSphereColliderPair[] sphereColliders=[];
        public CapsuleCollider[] capsuleColliders=[];
    }
    public class LineRenderer:Renderer {}
    public class TrailRenderer:Renderer {}
    public class ParticleSystemRenderer:Renderer {}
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
        public struct MainModule {public ParticleSystemSimulationSpace simulationSpace;public Transform customSimulationSpace;}
        public struct ShapeModule
        {
            public bool enabled;
            public ParticleSystemShapeType shapeType;
            public MeshRenderer meshRenderer;
            public SkinnedMeshRenderer skinnedMeshRenderer;
            public SpriteRenderer spriteRenderer;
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
        public MainModule main;
        public ShapeModule shape;
        public CollisionModule collision;
        public TriggerModule trigger;
        public SubEmittersModule subEmitters;
        public LightsModule lights;
    }
}
namespace UnityEngine.Animations
{
    [Flags] public enum Axis {None=0,X=1,Y=2,Z=4}
    public struct ConstraintSource {public Transform sourceTransform;public float weight;}
    public interface IConstraint
    {
        int sourceCount {get;}
        ConstraintSource GetSource(int index);
        bool constraintActive {get;set;}
        bool locked {get;set;}
        float weight {get;set;}
    }
    public abstract class Constraint:Behaviour,IConstraint
    {
        public List<ConstraintSource> sources=new();
        public int sourceCount=>sources.Count;
        public ConstraintSource GetSource(int index)=>sources[index];
        public bool constraintActive {get;set;}
        public bool locked {get;set;}
        public float weight {get;set;}=1;
    }
    public class ParentConstraint:Constraint {}
    public class RotationConstraint:Constraint {}
    public class ScaleConstraint:Constraint {}
    public class PositionConstraint:Constraint {}
    public class AimConstraint:Constraint {public Transform worldUpObject;}
    public class LookAtConstraint:Constraint {public Transform worldUpObject;}
}
