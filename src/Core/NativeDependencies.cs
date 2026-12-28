using System.Linq;
using UnityEngine;
using V = Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Older YAML stores six fixed plane/trigger slots. Keep intermediate
    // holes when upgrading to lists so source indices remain meaningful.
    static V ParticleLinks(V module,string name,string prefix)
    {
        if(Field(module,name) is {} entries)return entries;
        var slots=Enumerable.Range(0,6).Select(i=>Field(module,prefix+i)??V.Reference(0)).ToArray();
        int count=System.Array.FindLastIndex(slots,p=>Field(p,"fileID")?.Scalar!="0")+1;
        return V.Sequence(slots[..count]);
    }

    // Migrate the particle data used by MA's ClapSample to the layout
    // shared with NDMF's BuiltinResourceTest. Never overwrite authored data.
    static V ParticleDefault(V data,string owner,string name)
    {
        static V Pair(string x,string y)=>V.Mapping(("x",V.Text(x)),("y",V.Text(y)));
        static V EmptyCurve()=>V.Mapping(("m_Curve",V.Sequence()),("m_PreInfinity",V.Text("2")),
            ("m_PostInfinity",V.Text("2")),("m_RotationOrder",V.Text("4")));
        return (owner,name) switch
        {
            ("ParticleSystem","emitterVelocityMode") when Field(data,"useRigidbodyForVelocity") is {} mode=>
                V.Text(ReadBool(mode)?"1":"0"),
            ("ParticleSystem","LifetimeByEmitterSpeedModule")=>V.Mapping(("enabled",V.Text("0")),
                ("m_Curve",V.Mapping(("minMaxState",V.Text("0")),("scalar",V.Text("1")),("minScalar",V.Text("1")),
                    ("maxCurve",EmptyCurve()),("minCurve",EmptyCurve()))),("m_Range",Pair("0","1"))),
            ("InitialModule","customEmitterVelocity")=>Position(Vector3.zero),
            ("InitialModule","gravitySource") or ("TriggerModule","colliderQueryMode")=>V.Text("0"),
            // A burst inserted by prefab property overrides can omit zero
            // fields, even when its count curve has explicit nonzero keys.
            ("ParticleSystemEmissionBurst","time") or ("MinMaxCurve","minMaxState") or
                ("Keyframe","time" or "inSlope" or "outSlope" or "weightedMode")=>V.Text("0"),
            ("Gradient","m_ColorSpace")=>V.Text("-1"),
            ("TrailModule","textureScale")=>Pair("1","1"),
            ("CollisionModule","m_Planes")=>ParticleLinks(Field(data,owner),name,"plane"),
            ("TriggerModule","primitives")=>ParticleLinks(Field(data,owner),name,"collisionShape"),
            ("ParticleSystemRenderer","m_MeshDistribution" or "m_FreeformStretching" or "m_UseCustomTrailVertexStreams")=>V.Text("0"),
            ("ParticleSystemRenderer","m_RotateWithStretchDirection" or "m_MeshWeighting" or "m_MeshWeighting1"
                or "m_MeshWeighting2" or "m_MeshWeighting3")=>V.Text("1"),
            ("ParticleSystemRenderer","m_TrailVertexStreams")=>V.Text("00010304"),
            _=>null
        };
    }

    // Native modules have a different wire shape from their scripting API.
    // Keep the raw records for export and supply typed links to AAO's collectors.
    void BindNativeDependencies(Component component, V fields)
    {
        if (component is Cloth cloth)
            cloth.enabled = Flag(fields, "m_Enabled", true);
        if (component is Animation legacy)
        {
            legacy.playAutomatically = Flag(fields, "m_PlayAutomatically", legacy.playAutomatically);
            AnimationClip ResolveClip(V clip)
            {
                if (Field(clip, "guid") is {} guid && !assetAliases.ContainsKey(guid.Scalar) &&
                    !assetAliases.ContainsKey(guid.Scalar + ":" + clip["fileID"].Scalar))
                {
                    AnimationIndex.OpaqueController = true;
                    return null;
                }
                return (AnimationClip)Read(typeof(AnimationClip), clip);
            }
            if (Field(fields, "m_Animation") is {} primary) legacy.clip = ResolveClip(primary);
            legacy.clips = Items(Field(fields, "m_Animations")).Select(ResolveClip).ToArray();
        }
        if (component is not ParticleSystem particles) return;

        T Link<T>(V v) where T : Component => v == null ? null : (T)Read(typeof(T), v);
        if (Field(fields,"moveWithTransform") is {} space)
            particles.main.simulationSpace = (ParticleSystemSimulationSpace)Read(typeof(ParticleSystemSimulationSpace), space);
        if (Field(fields,"moveWithCustomTransform") is {} custom)
        {
            particles.main.customSimulationSpace = Link<Transform>(custom);
            if (particles.main.customSimulationSpace) particles.main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        }
        particles.main.maxParticles = (int)Number(Field(fields,"InitialModule"),"maxNumParticles",particles.main.maxParticles);
        particles.emission.rate = Number(Field(Field(fields,"EmissionModule"),"rateOverTime"),"scalar");
        if (Field(fields,"ShapeModule") is {} shape)
        {
            particles.shape.enabled = Flag(shape,"enabled");
            particles.shape.radius = Number(Field(shape,"radius"),"value");
            particles.shape.shapeType = (ParticleSystemShapeType)(int)Number(shape,"type");
            particles.shape.meshRenderer = Link<MeshRenderer>(Field(shape,"m_MeshRenderer"));
            particles.shape.skinnedMeshRenderer = Link<SkinnedMeshRenderer>(Field(shape,"m_SkinnedMeshRenderer"));
            particles.shape.spriteRenderer = Link<SpriteRenderer>(Field(shape,"m_SpriteRenderer"));
        }
        TrackParticleSettings(particles);
        if (Field(fields,"CollisionModule") is {} collision)
        {
            particles.collision.enabled = Flag(collision,"enabled");
            particles.collision.type = (ParticleSystemCollisionType)(int)Number(collision,"type");
            particles.collision.planes = Items(ParticleLinks(collision,"m_Planes","plane")).Select(Link<Transform>).ToArray();
        }
        if (Field(fields,"TriggerModule") is {} trigger)
        {
            particles.trigger.enabled = Flag(trigger,"enabled");
            particles.trigger.colliders = Items(ParticleLinks(trigger,"primitives","collisionShape")).Select(Link<Component>).ToArray();
        }
        if (Field(fields,"SubModule") is {} sub)
        {
            particles.subEmitters.enabled = Flag(sub,"enabled");
            particles.subEmitters.systems = Items(Field(sub,"subEmitters")).Select(e=>Link<ParticleSystem>(Field(e,"emitter"))).ToArray();
        }
        if (Field(fields,"LightsModule") is {} lights)
        {
            particles.lights.enabled = Flag(lights,"enabled");
            particles.lights.light = Link<Light>(Field(lights,"light"));
        }
        if (Field(fields,"TrailModule") is {} trails)
            particles.trails.enabled = Flag(trails,"enabled");
        if (Field(fields,"ShapeModule") is {} module && Field(module,"m_Mesh") is {} meshField)
        {
            particles.shape.mesh=ParticleMesh(particles,meshField,out _);
            if(particles.Source!=null && particles.shape.mesh && Field(meshField,"$snapshot")==null)
            {
                var replacement=V.Mapping(("$snapshot",V.Text(particles.shape.mesh.Id)));
                particles.Source.SetField("ShapeModule",V.Mapping(module.Entries.Select(pair=>
                    (pair.Key.Scalar,pair.Key.Scalar=="m_Mesh"?replacement:pair.Value)).ToArray()));
            }
        }
    }
}
