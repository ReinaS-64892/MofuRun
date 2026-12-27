using System;
using System.Linq;
using System.Collections.Generic;
using Unilacrum;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unilacrum
{
    public sealed partial class SceneDocument
    {
        internal string DuplicateMesh(string id)
        {
            var copy = Data.Meshes.Single(m => m.Id == id).Clone();
            int suffix = 1;
            do copy.Id = $"{id}-mofu-{suffix++}"; while (meshes.ContainsKey(copy.Id));
            meshes.Add(copy.Id, new SceneMesh(copy));
            Data.Meshes.Add(copy);
            return copy.Id;
        }
        internal void ClearColors(string id)
        {
            var data = Data.Meshes.Single(m => m.Id == id);
            data.Colors.Clear();
            meshes[id] = new SceneMesh(data);
        }
    }
}

namespace UnityEngine
{
    namespace Rendering
    {
        public enum VertexAttribute { Position, Color }
        public record struct VertexAttributeDescriptor(VertexAttribute attribute);
    }
    public class Mesh(SceneDocument scene, string id, bool temporary) : Object
    {
        internal string Id => id;
        internal bool Temporary => temporary;
        internal Mesh Copy() => new(scene, scene.DuplicateMesh(id), true);
        public Color[]? colors
        {
            set
            {
                if (value != null || !Temporary) throw new NotSupportedException();
                scene.ClearColors(id);
            }
        }
        public IEnumerable<VertexAttributeDescriptor> GetVertexAttributes()
        {
            yield return new(VertexAttribute.Position);
            if (scene.Meshes[id].Colors.Count > 0) yield return new(VertexAttribute.Color);
        }
        internal static void Bind(SceneDocument scene, IEnumerable<GameObject> objects)
        {
            var assets = scene.Meshes.Keys.ToDictionary(key => key, key => new Mesh(scene, key, false));
            foreach (var go in objects)
            {
                var node = go.Node;
                if (node.MeshId.Length == 0) continue;
                MeshComponent renderer = node.Deformation == null ? new MeshFilter() : new SkinnedMeshRenderer();
                renderer.gameObject = go;
                renderer.Asset = assets[node.MeshId];
                go.Components.Add(renderer);
            }
        }
    }
    public abstract class MeshComponent : Component { internal Mesh Asset; }
    public class MeshFilter : MeshComponent { }
    public class SkinnedMeshRenderer : MeshComponent { }
}
namespace UnityEditor
{
    public class SerializedObject(Component owner)
    {
        readonly SerializedProperty mesh = new() { objectReferenceValue = ((MeshComponent)owner).Asset };
        public SerializedProperty FindProperty(string key) => key == "m_Mesh" ? mesh : null;
        public void ApplyModifiedPropertiesWithoutUndo()
        {
            var component = (MeshComponent)owner;
            component.Asset = (Mesh)mesh.objectReferenceValue;
            component.gameObject.Node.MeshId = component.Asset.Id;
        }
    }
    public class SerializedProperty { public UnityEngine.Object objectReferenceValue; }
}
