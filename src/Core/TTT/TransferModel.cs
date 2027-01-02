// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<string,GameObject> transferModels = new(StringComparer.OrdinalIgnoreCase);

    // These are project assets, not additional avatar instances. Keep their
    // hierarchy outside the build scene and share mesh/material identities with
    // the avatar so upstream region and target texture validation can compare them.
    GameObject TransferModel(ResourceReference link)
    {
        if (!resourceFiles.TryGetValue(link.Guid,out var path) ||
            !(IsModel(path) || path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Missing UV transfer model {link.Guid}:{link.FileId}");
        var template = ResolvePrefab(link.Guid);
        var root = PrefabRoot(template,link.Guid);
        if (root.UnityIds()?.GameObject != link.FileId)
            throw new InvalidDataException($"Expected UV transfer model root {link.Guid}:{link.FileId}");
        if (transferModels.TryGetValue(link.Guid,out var cached)) return cached;
        BindModelRigs(template);
        var objects = new Dictionary<string,GameObject>();
        foreach (var node in template.Nodes)
            objects.Add(node.Id,new GameObject(node,objects) { Imported = true });
        foreach (var obj in objects.Values) obj.transform.parent?.gameObject.Children.Add(obj);
        var transforms = objects.Values.ToDictionary(o=>o.Node.UnityIds().Value.Transform,o=>o.transform);
        Transform Bone(ComponentValue value) => value == null ? null : transforms.GetValueOrDefault(LocalId(value));
        foreach (var obj in objects.Values)
        {
            var node = obj.Node;
            if (node.HumanoidAvatar is {} rig) obj.AddComponent<Animator>().BindSkeleton(rig);
            foreach (var component in node.Components.Where(c=>c.ClassId is 23 or 137))
            {
                var data = component.Properties;
                var geometry = component.ClassId == 137 ? data : node.Components.FirstOrDefault(c=>c.ClassId==33)?.Properties;
                if (Field(geometry,"m_Mesh") is not {} pointer || LinkedMesh(Root.Node,pointer) is not {} mesh) continue;
                Renderer renderer;
                if (component.ClassId == 137)
                {
                    var skin = obj.AddComponent<SkinnedMeshRenderer>();
                    skin.bones = Items(Field(data,"m_Bones")).Select(Bone).ToArray();
                    skin.rootBone = Bone(Field(data,"m_RootBone"));
                    renderer = skin;
                }
                else
                {
                    obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                    renderer = obj.AddComponent<MeshRenderer>();
                }
                renderer.sharedMesh = mesh;
                renderer.sharedMaterials = Items(Field(data,"m_Materials")).Select(MaterialSlot).ToArray();
            }
        }
        var model = objects[root.Id];
        transferModels.Add(link.Guid,model);
        RegisterAssetPath(link.Guid,LogicalAssetPath(path),model);
        editedPrefabs[model] = new(null,true,false);
        return model;

        Material MaterialSlot(ComponentValue slot)
        {
            if (Field(slot,"$snapshot") is not {} snapshot) return RendererMaterial(slot);
            string id = snapshot.Scalar;
            if (Materials.TryGetValue(id,out var material)) return material;
            int split = id.IndexOf('-');
            if (split != 32) throw new InvalidDataException("Unknown model material "+id);
            string guid = id[..split];
            return BindMaterial(AddModelMaterial(guid,LoadModel(guid).Scene.Materials[id[(split+1)..]],id));
        }
    }
}
