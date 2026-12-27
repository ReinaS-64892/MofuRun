using System;
using System.Linq;
using UnityEngine;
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
        var secondary = root.CreateChild("Secondary").AddComponent(198,"ParticleSystem");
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
            check(go.GetComponentsInChildren<FixedJoint>().Single().connectedBody?.name=="Body","Joint rigidbody link");
        }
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
}
