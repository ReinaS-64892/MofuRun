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
        public int subMeshCount => scene.Meshes[id].SubMeshIndexCounts.Count;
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
                bool skinned = node.Deformation != null && node.Deformation.StaticMeshBounds == null;
                if (!skinned) go.AddComponent<MeshFilter>().Asset = assets[node.MeshId];
                Renderer renderer = skinned ? new SkinnedMeshRenderer() : new MeshRenderer();
                renderer.gameObject = go;
                renderer.Asset = assets[node.MeshId];
                go.Components.Add(renderer);
            }
        }
    }
    public abstract class MeshComponent : Component
    {
        internal Mesh Asset;
        public Mesh sharedMesh => Asset;
    }
    public class MeshFilter : MeshComponent { }
    public abstract partial class Renderer : MeshComponent
    {
        public bool enabled { get => gameObject.Node.RendererEnabled; set => gameObject.Node.RendererEnabled = value; }
    }
    public partial class MeshRenderer : Renderer { }
    public partial class SkinnedMeshRenderer : Renderer { }
    public partial class Material : Object { }
}
namespace UnityEditor
{
    public class SerializedObject(Component owner)
    {
        public UnityEngine.Object targetObject => owner;
        readonly SerializedProperty mesh = new() { objectReferenceValue = (owner as MeshComponent)?.Asset };
        public SerializedProperty FindProperty(string key) => key == "m_Mesh" ? mesh : null;
        public void ApplyModifiedPropertiesWithoutUndo()
        {
            var component = (MeshComponent)owner;
            component.Asset = (Mesh)mesh.objectReferenceValue;
            component.gameObject.Node.MeshId = component.Asset.Id;
        }
    }
    public partial class SerializedProperty
    {
        public UnityEngine.Object objectReferenceValue;
        public string stringValue;
        public SerializedObject serializedObject;
        public SerializedProperty FindPropertyRelative(string key) => throw new NotSupportedException(key);
    }
}
