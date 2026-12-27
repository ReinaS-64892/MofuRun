using System;
using System.Collections.Generic;
using System.Linq;
using Unilacrum;
using Wire=Unilacrum.Wire;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Do not collect arbitrary unused library assets supplied in the package.
    readonly HashSet<string> inputMeshes=new(), inputMaterials=new(), inputTextures=new();
    void CaptureRenderResources()
    {
        foreach(var node in Scene.Nodes)
        {
            inputMeshes.Add(node.MeshId);
            inputMaterials.UnionWith(node.MaterialIds);
            if(node.Snapshots.TryGetValue("Renderer.materials",out var slots))
                inputMaterials.UnionWith(slots["m_Materials"].Children.Select(f=>f.GetValue<string>()));
        }
        foreach(var material in Scene.Materials.Values.Where(m=>inputMaterials.Contains(m.Id)))
            inputTextures.UnionWith(material.Textures.Select(t=>t.Id));
    }

    internal void PruneReplacedResources()
    {
        var keep=new HashSet<string>(StringComparer.Ordinal);
        void KeepSnapshot(Wire.SnapshotField field)
        {
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Reference) keep.Add(field.Reference);
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Text) keep.Add(field.Text);
            foreach(var child in field.Children) KeepSnapshot(child);
        }
        void KeepField(ComponentValue value)
        {
            switch(value.Kind)
            {
                case Kind.Scalar: keep.Add(value.Scalar); break;
                case Kind.Mapping:
                    if(Field(value,"guid") is {} guid && Field(value,"fileID") is {} file)
                    {
                        keep.Add(guid.Scalar+":"+file.Scalar);
                        keep.Add(guid.Scalar+"-"+file.Scalar);
                    }
                    foreach(var (_,child) in value.Entries) KeepField(child);
                    break;
                case Kind.Sequence:
                    foreach(var item in value.Items) KeepField(item);
                    break;
            }
        }
        foreach(var node in Scene.Nodes)
        {
            keep.Add(node.MeshId);
            keep.Add(node.RetainedMeshFilterId);
            keep.UnionWith(node.MaterialIds);
            foreach(var snapshot in node.Data.Snapshots)
                foreach(var field in snapshot.Fields) KeepSnapshot(field);
            foreach(var component in node.Components) KeepField(component.Properties);
        }
        Retain(Scene.Data.Meshes,m=>!inputMeshes.Contains(m.Id) || keep.Contains(m.Id));
        Retain(Scene.Data.Materials,m=>!inputMaterials.Contains(m.Id) || keep.Contains(m.Id) ||
            (m.External!=null && keep.Contains(m.External.Guid)));
        foreach(var material in Scene.Data.Materials)
            keep.UnionWith(material.Textures.Select(t=>t.Id));
        Retain(Scene.Data.Textures,t=>!inputTextures.Contains(t.Id) || keep.Contains(t.Id));
    }
}
