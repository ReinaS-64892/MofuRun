using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using Anatawa12.AvatarOptimizer.Processors.SkinnedMeshes;

namespace Unilacrum
{
    public sealed partial class SceneDocument
    {
        internal void UpdateIndices(string id, List<int>[] indices)
        {
            var data = Data.Meshes.Single(m => m.Id == id);
            data.Triangles.Clear();
            data.Triangles.Add(indices.SelectMany(list => list));
            if (data.Triangles.Count == 0)
                throw new NotSupportedException("Removing all faces would require rebuilding vertex channels");
            if (data.SubMeshIndexCounts.Count > 0)
            {
                data.SubMeshIndexCounts.Clear();
                data.SubMeshIndexCounts.Add(indices.Select(list => list.Count));
            }
            foreach (var i in data.QuadSubMeshes.ToArray())
                if (indices[i].Count == 0) data.QuadSubMeshes.Remove(i);
            meshes[id] = new SceneMesh(data);
        }
    }
}

namespace Anatawa12.AvatarOptimizer.Processors.SkinnedMeshes
{
    internal static class MeshExtensions
    {
        internal static MeshInfo2 GetMeshInfoFor(this BuildContext ctx, SkinnedMeshRenderer renderer) => new(renderer);
    }

    internal record Bone(int Index);
    internal record Shape(List<int> FramesBufferIndices);
    internal record Deltas(IReadOnlyList<System.Numerics.Vector3> Values)
    {
        public Vector3 this[int index] => Values.Count == 0 ? Vector3.zero : (Vector3)Values[index];
    }
    internal class BlendBuffer
    {
        public Dictionary<string, Shape> Shapes = new();
        public List<Deltas> DeltaVertices = new();
        public List<Deltas> DeltaNormals = new();

        public BlendBuffer(SceneDeformation deformation)
        {
            foreach (var frame in deformation.Frames)
            {
                if (!Shapes.TryGetValue(frame.Name, out var shape))
                    Shapes.Add(frame.Name, shape = new(new()));
                shape.FramesBufferIndices.Add(DeltaVertices.Count);
                DeltaVertices.Add(new(frame.DeltaVertices));
                DeltaNormals.Add(new(frame.DeltaNormals));
            }
        }
    }
    internal record Vertex(Vector3 Position, BlendBuffer BlendShapeBuffer, int BlendShapeBufferVertexIndex)
    {
        public List<(Bone, float)> BoneWeights = new();
    }
    internal class SubMesh(List<int> indices, Vertex[] vertices, bool quad, Action changed)
    {
        public void RemovePrimitives(string operation, Func<Vertex[], bool> predicate)
        {
            int width = quad ? 6 : 3;
            var kept = new List<int>();
            var polygon = new Vertex[quad ? 4 : 3];
            for (int offset = 0; offset < indices.Count; offset += width)
            {
                for (int i = 0; i < polygon.Length; i++)
                    polygon[i] = vertices[indices[offset + (i == 3 ? 5 : i)]];
                if (!predicate(polygon))
                    for (int i = 0; i < width; i++) kept.Add(indices[offset + i]);
            }
            if (kept.Count == indices.Count) return;
            indices.Clear();
            indices.AddRange(kept);
            changed();
        }
    }
    internal class MeshInfo2
    {
        public List<SubMesh> SubMeshes = new();
        internal MeshInfo2(SkinnedMeshRenderer renderer)
        {
            var node = renderer.gameObject.Node;
            var source = node.Scene.Meshes[node.MeshId];
            var buffer = new BlendBuffer(node.Deformation);
            var vertices = source.Vertices.Select((position, i) => new Vertex(position, buffer, i)).ToArray();
            foreach (var weight in node.Deformation.Influences)
                vertices[weight.Vertex].BoneWeights.Add((new Bone(weight.Bone), weight.Weight));

            var indices = new List<int>[source.SubMeshIndexCounts.Count];
            Mesh copy = null;
            void Commit()
            {
                copy ??= renderer.Asset.Copy();
                node.Scene.UpdateIndices(copy.Id, indices);
                renderer.Asset = copy;
                node.MeshId = copy.Id;
            }
            int start = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                var count = source.SubMeshIndexCounts[i];
                indices[i] = source.Triangles.Skip(start).Take(count).ToList();
                SubMeshes.Add(new SubMesh(indices[i], vertices, source.QuadSubMeshes.Contains(i), Commit));
                start += count;
            }
        }
    }
}
