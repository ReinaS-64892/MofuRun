using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Unilacrum;
using Unilacrum.AssetBundle;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;
using PlayerField=Unilacrum.AssetBundle.TypeTree.PlayerField;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static void SaveSettings(SceneNode node,string key,string type,IEnumerable<F> fields)
    {
        if(node.Snapshots.TryGetValue(key,out var prior))node.RemoveSnapshot(prior);
        node.AddSnapshot(new(key,type,fields,prior?.TypeNamespace??"",prior?.AssemblyName??"",prior?.MonoScriptAssemblyName??""));
    }

    void BindRenderer(Renderer renderer,V data)
    {
        if(renderer is SkinnedMeshRenderer skin && renderer.gameObject.Node.MeshId.Length==0)
        {
            if(Field(data,"m_Bones") is {} bones)skin.bones=(Transform[])Read(typeof(Transform[]),bones);
            if(Field(data,"m_RootBone") is {} root)skin.rootBone=(Transform)Read(typeof(Transform),root);
            if(Field(data,"m_AABB") is {} bounds)skin.localBounds=(Bounds)Read(typeof(Bounds),bounds);
            skin.updateWhenOffscreen=Flag(data,"m_UpdateWhenOffscreen");
            skin.quality=(SkinQuality)Number(data,"m_Quality");
            skin.skinnedMotionVectors=Flag(data,"m_SkinnedMotionVectors",true);
        }
        if(renderer is TrailRenderer trail)
        {
            trail.time=Number(data,"m_Time",trail.time);
            trail.minVertexDistance=Number(data,"m_MinVertexDistance",trail.minVertexDistance);
            trail.emitting=Flag(data,"m_Emitting",trail.emitting);
            trail.autodestruct=Flag(data,"m_Autodestruct",trail.autodestruct);
        }
        if(renderer is LineRenderer line)
        {
            line.positions=Items(Field(data,"m_Positions")).Select(p=>(Vector3)Read(typeof(Vector3),p)).ToArray();
            line.useWorldSpace=Flag(data,"m_UseWorldSpace",line.useWorldSpace);
            line.loop=Flag(data,"m_Loop",line.loop);
        }
        if(Field(data,"m_ProbeAnchor") is {} anchor)renderer.probeAnchor=(Transform)Read(typeof(Transform),anchor);
        if(Field(data,"m_LightProbeVolumeOverride") is {} probe)renderer.lightProbeProxyVolumeOverride=(GameObject)Read(typeof(GameObject),probe);
        renderer.shadowCastingMode=(ShadowCastingMode)Number(data,"m_CastShadows",(int)renderer.shadowCastingMode);
        renderer.receiveShadows=Flag(data,"m_ReceiveShadows",renderer.receiveShadows);
        renderer.allowOcclusionWhenDynamic=Flag(data,"m_DynamicOccludee",renderer.allowOcclusionWhenDynamic);
        renderer.staticShadowCaster=Flag(data,"m_StaticShadowCaster",renderer.staticShadowCaster);
        renderer.motionVectorGenerationMode=(MotionVectorGenerationMode)Number(data,"m_MotionVectors",(int)renderer.motionVectorGenerationMode);
        renderer.rayTracingMode=(RayTracingMode)Number(data,"m_RayTracingMode",(int)renderer.rayTracingMode);
        if(Field(data,"m_RenderingLayerMask") is {} mask)renderer.renderingLayerMask=uint.Parse(mask.Scalar,Invariant);
        if(Field(data,"m_RendererPriority") is {} priority)renderer.rendererPriority=int.Parse(priority.Scalar,Invariant);
        if(Field(data,"m_SortingLayerID") is {} layer)renderer.sortingLayerID=int.Parse(layer.Scalar,Invariant);
        if(Field(data,"m_SortingOrder") is {} order)renderer.sortingOrder=int.Parse(order.Scalar,Invariant);
        renderer.lightProbeUsage=(LightProbeUsage)Number(data,"m_LightProbeUsage",(int)renderer.lightProbeUsage);
        renderer.reflectionProbeUsage=(ReflectionProbeUsage)Number(data,"m_ReflectionProbeUsage",(int)renderer.reflectionProbeUsage);
    }

    void TrackProjectedRenderer(Renderer renderer,ObjectSnapshot snapshot,V data)
    {
        if(Field(data,"m_Materials") is {} slots)
            renderer.sharedMaterials=Items(slots).Select(RendererMaterial).ToArray();
        saveSdkChanges.Add(()=>
        {
            if(!renderer)return;
            var fields=snapshot.Data.Fields;
            var specs=ComponentLayout.RendererFields().ToDictionary(f=>f.Name);
            var previous=snapshot.Fields;
            for(int index=0;index<previous.Count;index++)
            {
                var prior=previous[index];
                string name=prior.Name;
                F field=name switch
                {
                    "m_Enabled"=>B(name,renderer.enabled),
                    "m_Materials"=>Vec(name,"PPtr<Material>",renderer.sharedMaterials
                        .Select(m=>Link("data","Material",m?ExportMaterial(m):""))),
                    _ when specs.TryGetValue(name,out var spec)=>RendererField(spec,renderer,prior),
                    _ when renderer is SkinnedMeshRenderer skin=>name switch
                    {
                        "m_Quality"=>I(name,(int)skin.quality),
                        "m_UpdateWhenOffscreen"=>B(name,skin.updateWhenOffscreen),
                        "m_SkinnedMotionVectors"=>B(name,skin.skinnedMotionVectors),
                        "m_RootBone"=>Link(name,"Transform",AssetKey(skin.rootBone)),
                        "m_Bones"=>Vec(name,"PPtr<Transform>",skin.bones.Select(b=>Link("data","Transform",AssetKey(b)))),
                        "m_AABB"=>F.Group(name,prior.TypeName,[PositionField("m_Center",skin.localBounds.center),
                            PositionField("m_Extent",skin.localBounds.extents)]),
                        _=>prior
                    },
                    _=>prior
                };
                fields[index]=field.Data;
            }
        });
    }

    void ReadRendererSettings(SceneNode node,Renderer renderer)
    {
        if(node.Snapshots.TryGetValue("Renderer.settings",out var settings))
            BindRenderer(renderer,V.Mapping(settings.Fields.Select(f=>(f.Name,SnapshotValue(f))).ToArray()));
        if(renderer is SkinnedMeshRenderer skin && node.Snapshots.TryGetValue("SkinnedMeshRenderer.settings",out var stored))
        {
            if(stored.Fields.Find("m_AABB") is {} box)skin.localBounds=(Bounds)Read(typeof(Bounds),SnapshotValue(box));
            if(skin.bones.Length==0 && stored.Fields.Find("m_RootBone") is {} root)
                skin.rootBone=(Transform)Read(typeof(Transform),SnapshotValue(root));
        }
        var slots=node.Snapshots.TryGetValue("Renderer.materials",out var materials)
            ? materials["m_Materials"].Children.Select(f=>f.GetValue<string>()).ToArray() : node.MaterialIds;
        inputMaterials.UnionWith(slots);
        renderer.sharedMaterials=slots.Select(id=>id==""?null:Materials[id]).ToArray();
    }

    // SceneNode has one non-null material per submesh. The player's slot
    // list can be shorter, longer (extra passes) or have explicit nulls.
    void WriteMaterialSlots(SceneNode node,Renderer renderer,int submeshes)
    {
        var slots=renderer.sharedMaterials.Select(m=>m?ExportMaterial(m):"").ToArray();
        int count=Math.Max(1,submeshes);
        var primary=new string[count];
        for(int i=0;i<count;i++)
        {
            string value=slots.Length==0?"":slots[Math.Min(i,slots.Length-1)];
            if(value=="")value=node.MaterialIds.ElementAtOrDefault(i)??slots.FirstOrDefault(s=>s!="")??
                node.MaterialIds.FirstOrDefault()??LinkedMaterial(V.Reference(10303,BuiltinExtra,0)).Id;
            primary[i]=value;
        }
        if(!node.MaterialIds.SequenceEqual(primary))node.SetMaterials(primary);
        if(slots.SequenceEqual(primary))
        {
            if(node.Snapshots.TryGetValue("Renderer.materials",out var stale))node.RemoveSnapshot(stale);
            return;
        }
        SaveSettings(node,"Renderer.materials",renderer.GetType().Name,[
            Vec("m_Materials","PPtr<Material>",slots.Select(id=>Link("data","Material",id)))]);
    }

    void WriteRendererSettings(SceneNode node,Renderer renderer)
    {
        const string key="Renderer.settings";
        var existing=node.Snapshots.GetValueOrDefault(key);
        if(existing!=null || renderer.Source!=null || renderer.probeAnchor || renderer.lightProbeProxyVolumeOverride ||
            renderer.lightProbeUsage!=LightProbeUsage.BlendProbes || renderer.reflectionProbeUsage!=ReflectionProbeUsage.BlendProbes ||
            renderer.motionVectorGenerationMode!=MotionVectorGenerationMode.Object || renderer.rayTracingMode!=RayTracingMode.DynamicTransform ||
            renderer.staticShadowCaster || renderer.renderingLayerMask!=1 || renderer.rendererPriority!=0 ||
            renderer.sortingLayerID!=0 || renderer.sortingOrder!=0 ||
            renderer.shadowCastingMode!=ShadowCastingMode.On || !renderer.receiveShadows || !renderer.allowOcclusionWhenDynamic)
        {
            var fields=TypeTree.RendererFields.Where(s=>s.Name is not ("m_Enabled" or "m_Materials"))
                .Select(s=>RendererField(s,renderer,existing?.Fields.Find(s.Name))).ToArray();
            SaveSettings(node,key,renderer.GetType().Name,fields);
        }
        if(renderer is not SkinnedMeshRenderer skin)return;
        const string skinKey="SkinnedMeshRenderer.settings";
        var captured=node.Snapshots.GetValueOrDefault(skinKey);
        var fieldsByName=captured?.Fields.ToDictionary(f=>f.Name)??new();
        if(skin.bones.Length==0 && (skin.rootBone || fieldsByName.ContainsKey("m_RootBone")))
            fieldsByName["m_RootBone"]=Link("m_RootBone","Transform",AssetKey(skin.rootBone));
        if(fieldsByName.TryGetValue("m_AABB",out var aabb))
            fieldsByName["m_AABB"]=F.Group("m_AABB",aabb.TypeName,[
                PositionField("m_Center",skin.localBounds.center),PositionField("m_Extent",skin.localBounds.extents)]);
        if(fieldsByName.ContainsKey("m_BlendShapeWeights"))
            fieldsByName["m_BlendShapeWeights"]=Vec("m_BlendShapeWeights","float",Enumerable.Range(0,skin.sharedMesh.blendShapeCount)
                .Select(i=>N("data",skin.GetBlendShapeWeight(i))));
        if(fieldsByName.Count>0)SaveSettings(node,skinKey,skin.GetType().Name,fieldsByName.Values);
    }

    // Match the fallback settings in Unilacrum.RenderingWriter, preserving
    // all captured player fields outside the subset editable by build passes.
    F RendererField(PlayerField spec,Renderer renderer,F prior)
    {
        string name=spec.Name;
        switch(name)
        {
            case "m_ProbeAnchor":return F.Reference(name,spec.Source,AssetKey(renderer.probeAnchor));
            case "m_LightProbeVolumeOverride":return F.Reference(name,spec.Source,AssetKey(renderer.lightProbeProxyVolumeOverride));
            case "m_CastShadows":return F.Scalar(name,spec.Source,(int)renderer.shadowCastingMode);
            case "m_LightProbeUsage":return F.Scalar(name,spec.Source,(uint)renderer.lightProbeUsage);
            case "m_ReflectionProbeUsage":return F.Scalar(name,spec.Source,(uint)renderer.reflectionProbeUsage);
            case "m_ReceiveShadows":return B(name,renderer.receiveShadows);
            case "m_DynamicOccludee":return B(name,renderer.allowOcclusionWhenDynamic);
            case "m_StaticShadowCaster":return B(name,renderer.staticShadowCaster);
            case "m_MotionVectors":return F.Scalar(name,spec.Source,(int)renderer.motionVectorGenerationMode);
            case "m_RayTracingMode":return F.Scalar(name,spec.Source,(uint)renderer.rayTracingMode);
            case "m_RenderingLayerMask":return F.Scalar(name,spec.Source,renderer.renderingLayerMask);
            case "m_RendererPriority":return F.Scalar(name,spec.Source,renderer.rendererPriority);
            case "m_SortingLayerID":return F.Scalar(name,spec.Source,renderer.sortingLayerID);
            case "m_SortingOrder":return F.Scalar(name,spec.Source,renderer.sortingOrder);
        }
        if(prior!=null)return prior;
        if(Field(renderer.Source?.Properties,name) is {} raw && spec.Members.Length==0)
        {
            switch(spec.Source)
            {
                case "bool":return B(name,ReadBool(raw));
                case "byte":case "ushort":case "uint":return F.Scalar(name,spec.Source,uint.Parse(raw.Scalar,Invariant));
                case "int":case "short":case "Enum":return F.Scalar(name,spec.Source,int.Parse(raw.Scalar,Invariant));
                case "PPtr<Transform>":return F.Reference(name,spec.Source,AssetKey((Transform)Read(typeof(Transform),raw)));
            }
        }
        if(spec.Source.StartsWith("PPtr<",StringComparison.Ordinal))return F.Reference(name,spec.Source,"");
        if(spec.Members.Length!=0)return F.Group(name,spec.Source,spec.Members.Select(m=>RendererField(m,renderer,null)));
        return spec.Source switch
        {
            "bool"=>B(name,name=="m_SmallMeshCulling"),
            "float"=>N(name,name is "x" or "y"?1:0),
            "byte" or "ushort" or "uint"=>F.Scalar(name,spec.Source,name switch
            {
                "m_RayTracingAccelStructBuildFlags"=>1u,"m_LightmapIndex" or "m_LightmapIndexDynamic"=>65535u,_=>0u
            }),
            "int" or "short" or "Enum"=>F.Scalar(name,spec.Source,0),
            _=>throw new InvalidDataException($"Unknown renderer field {name}")
        };
    }
}
