using System;
using System.Linq;
using UnityEngine;
using VRC.SDKBase.Validation.Performance;
using VRC.SDKBase.Validation.Performance.Stats;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using Unilacrum;
using static Unilacrum.ComponentValue;

internal static class NativeDependencyTests
{
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var scene = new SceneDocument();
        var root = scene.CreateGameObject("Root");
        root.CreateChild("Unused");
        var anchor = root.CreateChild("Space");
        var plane = root.CreateChild("Plane");
        var trigger = root.CreateChild("Trigger").AddBoxCollider(System.Numerics.Vector3.One);
        var light = root.CreateChild("Light").AddComponent(108, "Light");
        var body = root.CreateChild("Body");
        var connected = body.AddComponent(54, "Rigidbody");
        var link = root.CreateChild("Link");
        link.AddBoxCollider(System.Numerics.Vector3.One);
        link.AddComponent(54, "Rigidbody");
        link.AddComponent(138, "FixedJoint", ("m_ConnectedBody", connected.Reference));
        var oldPlane=root.CreateChild("LegacyPlane");
        var oldTrigger=root.CreateChild("LegacyTrigger").AddBoxCollider(System.Numerics.Vector3.One);
        var secondary = root.CreateChild("Secondary").AddComponent(198,"ParticleSystem",
            ("CollisionModule",Mapping(("enabled",Text("1")),("plane0",Reference(0)),("plane2",oldPlane.TransformReference))),
            ("TriggerModule",Mapping(("enabled",Text("1")),("collisionShape4",oldTrigger.Reference))));
        var primary = root.CreateChild("Primary");
        primary.AddComponent(199, "ParticleSystemRenderer");
        primary.AddComponent(198, "ParticleSystem",
            ("InitialModule",Mapping(("maxNumParticles", Text("1024")))),
            ("moveWithTransform", Text("2")), ("moveWithCustomTransform", anchor.TransformReference),
            ("CollisionModule",Mapping(("enabled",Text("1")),("m_Planes",Sequence(plane.TransformReference)))),
            ("TriggerModule",Mapping(("enabled",Text("1")),("primitives",Sequence(trigger.Reference)))),
            ("SubModule",Mapping(("enabled",Text("1")),("subEmitters",Sequence(Mapping(("emitter",secondary.Reference)))))),
            ("LightsModule",Mapping(("enabled",Text("1")),("light",light.Reference))),
            ("TrailModule",Mapping(("enabled",Text("1")))));
        for (int i=0; i<2; ++i)
        {
            scene = run(scene, true, ["--trace-and-optimize"]);
            var go = new MofuRun.SceneBinding(scene).Root;
            check(go.transform.Find("Unused")==null,"AAO collects unused node");
            var ps = go.transform.Find("Primary").GetComponent<ParticleSystem>();
            check(ps.main.maxParticles==1024 && ps.main.customSimulationSpace?.name=="Space" &&
                ps.collision.GetPlane(0)?.name=="Plane" && ps.trigger.GetCollider(0)?.name=="Trigger" &&
                ps.lights.light?.name=="Light" && ps.subEmitters.GetSubEmitterSystem(0)?.name=="Secondary" &&
                ps.GetComponent<ParticleSystemRenderer>() && ps.trails.enabled,"Retain particle module targets");
            var old=ps.subEmitters.GetSubEmitterSystem(0);
            check(old.collision.planeCount==3 && !old.collision.GetPlane(0) && old.collision.GetPlane(2)?.name=="LegacyPlane" &&
                old.trigger.colliderCount==5 && old.trigger.GetCollider(4)?.name=="LegacyTrigger","Legacy particle dependencies");
            var stats = new AvatarPerformanceStats(false);
            AvatarPerformance.CalculatePerformanceStats("Root",go,stats,false);
            check(stats.particleSystemCount==2 && stats.particleTotalCount==1024 && stats.particleTrailsEnabled==true &&
                stats.particleCollisionEnabled==true && stats.physicsRigidbodyCount==2 && stats.lightCount==1,
                "Particle and physics metrics");
            check(go.GetComponentsInChildren<FixedJoint>().Single().connectedBody?.name=="Body","Joint rigidbody link");
        }
        VerifyMetrics(check);
        VerifyBuildMarkers(run,check);
        var clothScene = new SceneDocument();
        root = clothScene.CreateGameObject("Avatar");
        var capsule = root.CreateChild("Capsule").AddComponent(136,"CapsuleCollider");
        var sphere = root.CreateChild("Sphere").AddComponent(135,"SphereCollider");
        root.AddComponent(183,"Cloth",("m_Enabled",Text("0")),
            ("m_CapsuleColliders",Sequence(capsule.Reference)),
            ("m_SphereColliders",Sequence(Mapping(("first",sphere.Reference),("second",Reference(0))))));
        var cloth = new MofuRun.SceneBinding(clothScene).Root.GetComponent<Cloth>();
        check(!cloth.enabled && cloth.capsuleColliders.Single().name=="Capsule" &&
            cloth.sphereColliders.Single().first.name=="Sphere","Read native cloth dependencies");
    }

    static void VerifyBuildMarkers(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var scene=new SceneDocument();
        var avatar=scene.CreateGameObject("Avatar");
        var armature=avatar.CreateChild("Armature");
        var strand=armature.CreateChild("Hair");
        strand.AddBoxCollider(System.Numerics.Vector3.One);
        armature.AddMonoBehaviour("a8d5b07828ba4eefb9acc305478369d0",("m_groupedBones",Sequence(strand.GameObjectReference)));
        avatar.AddMonoBehaviour("1895bf16884f4064f8e9550e7493c205",("armatureRoot",armature.TransformReference));
        var collider=armature.AddMonoBehaviour("718f4be58b24469b954a517d5adafdbf",
            ("m_root",armature.TransformReference),("m_colliderType",Text("1")),("m_radius",Text(".15")));
        ComponentValue Override(ComponentValue v)=>Mapping(("m_override",Text("1")),("m_value",v));
        strand.AddMonoBehaviour("88fc3a5ff09b438f81fadf9e76c432d1",("m_root",strand.TransformReference),
            ("m_baseRadius",Override(Text(".05"))),("m_colliders",Override(Sequence(collider.Reference))));
        var binding=new MofuRun.SceneBinding(scene);
        var bone=binding.Root.GetComponentsInChildren<nadena.dev.ndmf.multiplatform.components.PortableDynamicBone>().Single();
        check(bone.Root.name=="Hair" && bone.Colliders.Override && bone.Colliders.Value.Single().Radius==.15f &&
            bone.BaseRadius.Value==.05f,"Portable dynamics overrides");
        var result=run(scene,true,[]);
        check(result.Nodes.SelectMany(n=>n.Components).Single().ClassId==65 &&
            result.Roots.Single().Find("Armature/Hair")!=null,"Remove MA and NDMF editor-only markers");

        foreach(bool detect in new[]{false,true})
        {
            var legacy=new SceneDocument();
            avatar=legacy.CreateGameObject("Root");
            var unused=avatar.CreateChild("Unused");
            unused.CreateChild("Extra").AddBoxCollider(System.Numerics.Vector3.One);
            legacy.AddMaterial("mat",System.Numerics.Vector3.One);
            legacy.AddMesh("mesh",[System.Numerics.Vector3.Zero,System.Numerics.Vector3.UnitX,System.Numerics.Vector3.UnitY],[0,1,2]);
            PlaybackTests.Skin(unused,"Part","Smile").Tag="EditorOnly";
            avatar.AddMonoBehaviour("7b270464bef14d6dbb216759c19a83a6",("detectExtraChild",Text(detect?"1":"0")));
            var output=run(legacy,true,[]).Roots.Single();
            check((output.Find("Unused/Extra")!=null)==detect && output.Find("Unused/Part")==null,
                "Legacy AAO bone collection honors extra children");
        }
    }

    static void VerifyMetrics(Action<bool,string> check)
    {
        var scene = new SceneDocument();
        var root = scene.CreateGameObject("Root");
        root.CreateChild("A");
        root.CreateChild("B");
        root.CreateChild("C");
        var model = new MofuRun.SceneBinding(scene).Root;
        var first = model.transform.Find("A").gameObject.AddComponent<VRCPositionConstraint>();
        var second = model.transform.Find("B").gameObject.AddComponent<VRCRotationConstraint>();
        var last = model.transform.Find("C").gameObject.AddComponent<VRCParentConstraint>();
        second.Sources.Add(new(first.transform,1,default,default));
        last.Sources.Add(new(second.transform,1,default,default));
        var descriptor = model.AddComponent<VRCAvatarDescriptor>();
        descriptor.enableFaceTracking = true;
        descriptor.faceTrackingParameterBehaviors.Add(new() {
            combineMode = VRCAvatarDescriptor.ParameterBehaviorCombineMode.Custom,
            outputParameterName = "Blink", customExpression = "max(EyeClosedLeft, EyeClosedRight) * 0.5" });
        var stats = new AvatarPerformanceStats(false);
        var mesh=new Mesh {vertices=[Vector3.zero,Vector3.one,Vector3.up],subMeshCount=1};
        mesh.SetTriangles(new[]{0,1,2},0);
        first.gameObject.AddComponent<MeshRenderer>();
        first.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        first.transform.localPosition=new Vector3(-2,1,0);
        first.transform.localScale=new Vector3(-2,1,1);
        var skin=last.gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh=mesh;
        skin.rootBone=second.transform;
        skin.localBounds=new Bounds(Vector3.zero,new Vector3(2,2,2));
        second.transform.localPosition=new Vector3(1,0,2);
        AvatarPerformance.CalculatePerformanceStats("Root",model,stats,false);
        check(stats.aabb is {} bounds && bounds.min==new Vector3(-4,-1,0) && bounds.max==new Vector3(2,2,3) &&
            stats.polyCount==2,"Bounds use negative renderer scale and the skin root");
        check(stats.constraintsCount==3 && stats.constraintDepth==3 &&
            stats.faceTrackingOperations==4 && stats.forwardedParametersCount==1,"VRChat dependency and expression counts");
        first.Sources.Add(new(last.transform,1,default,default));
        AvatarPerformance.CalculatePerformanceStats("Root",model,stats,false);
        check(stats.constraintDepth==null,"Cyclic constraints have no depth");
    }
}
