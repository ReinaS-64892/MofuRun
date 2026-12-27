using System.Linq;
using UnityEngine;
using V = Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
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
        if (Field(fields,"ShapeModule") is {} shape)
        {
            particles.shape.enabled = Flag(shape,"enabled");
            particles.shape.shapeType = (ParticleSystemShapeType)(int)Number(shape,"type");
            particles.shape.meshRenderer = Link<MeshRenderer>(Field(shape,"m_MeshRenderer"));
            particles.shape.skinnedMeshRenderer = Link<SkinnedMeshRenderer>(Field(shape,"m_SkinnedMeshRenderer"));
            particles.shape.spriteRenderer = Link<SpriteRenderer>(Field(shape,"m_SpriteRenderer"));
        }
        if (Field(fields,"CollisionModule") is {} collision)
        {
            particles.collision.enabled = Flag(collision,"enabled");
            particles.collision.type = (ParticleSystemCollisionType)(int)Number(collision,"type");
            particles.collision.planes = Items(Field(collision,"m_Planes")).Select(Link<Transform>).ToArray();
        }
        if (Field(fields,"TriggerModule") is {} trigger)
        {
            particles.trigger.enabled = Flag(trigger,"enabled");
            particles.trigger.colliders = Items(Field(trigger,"primitives")).Select(Link<Component>).ToArray();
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
    }
}
