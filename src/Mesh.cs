using System;
using System.Collections.Generic;
using System.Linq;
using Unilacrum;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;

namespace UnityEngine
{
    public partial class Mesh : Object
    {
        internal bool Temporary = true;
        internal string Id;
        public IndexFormat indexFormat;
        public Bounds bounds;
        public Vector3[] vertices = [], normals = [];
        public Vector4[] tangents = [];
        Color[] vertexColors = [];
        public Color[]? colors { get => vertexColors; set => vertexColors = value ?? []; }
        public Color32[] colors32
        {
            get => Array.ConvertAll(vertexColors,c => (Color32)c);
            set => vertexColors = Array.ConvertAll(value,c => (Color)c);
        }
        public int vertexCount => vertices.Length;
        internal Vector2[][] channels = Enumerable.Range(0,8).Select(_ => Array.Empty<Vector2>()).ToArray();
        internal (MeshTopology topology,int[] indices)[] parts = [];
        public int subMeshCount
        {
            get => parts.Length;
            set
            {
                int first = parts.Length;
                Array.Resize(ref parts,value);
                for (int i=first;i<value;i++) parts[i]=(MeshTopology.Triangles,[]);
            }
        }
        public Matrix4x4[] bindposes = [];
        internal byte[] Counts = [];
        internal BoneWeight1[] Weights = [];
        internal record Frame(float Weight,Vector3[] Positions,Vector3[] Normals,Vector3[] Tangents);
        internal record Channel(string Name,List<Frame> Frames);
        internal List<Channel> Shapes = new();
        public int blendShapeCount => Shapes.Count;
        public string GetBlendShapeName(int index) => Shapes[index].Name;
        public int GetBlendShapeIndex(string name) => Shapes.FindIndex(c => c.Name == name);
        public int GetBlendShapeFrameCount(int index) => Shapes[index].Frames.Count;
        public float GetBlendShapeFrameWeight(int index,int frame) => Shapes[index].Frames[frame].Weight;
        public void GetBlendShapeFrameVertices(int index,int frame,Vector3[] pos,Vector3[] norm,Vector3[] tan)
        {
            var f = Shapes[index].Frames[frame];
            static void Fill(Vector3[] channel,Vector3[] output)
            {
                if (output == null) return;
                if (channel.Length==0) Array.Clear(output);
                else channel.CopyTo(output,0);
            }
            Fill(f.Positions,pos);
            Fill(f.Normals,norm);
            Fill(f.Tangents,tan);
        }
        public void AddBlendShapeFrame(string name,float weight,Vector3[] pos,Vector3[] norm,Vector3[] tan)
        {
            if (Shapes.Count==0 || Shapes[^1].Name != name) Shapes.Add(new(name,new()));
            static Vector3[] Delta(Vector3[] values) => values == null || values.All(v=>v==Vector3.zero) ? [] : values.ToArray();
            Shapes[^1].Frames.Add(new(weight,pos.ToArray(),Delta(norm),Delta(tan)));
        }
        public void Clear()
        {
            vertices=[]; normals=[]; tangents=[]; vertexColors=[]; parts=[]; bindposes=[]; Counts=[]; Weights=[];
            for(int i=0;i<channels.Length;i++) channels[i]=[];
            Shapes.Clear();
        }
        internal Mesh Copy()
        {
            // Plain channel data is immutable between property assignments in the build passes.
            var copy = (Mesh)MemberwiseClone();
            copy.Temporary=true;
            copy.channels=channels.ToArray();
            copy.parts=parts.ToArray();
            copy.Shapes=Shapes.Select(c=>new Channel(c.Name,new(c.Frames))).ToList();
            return copy;
        }
        public NativeArray<byte> GetBonesPerVertex() => new(Counts,Allocator.Temp);
        public NativeArray<BoneWeight1> GetAllBoneWeights() => new(Weights,Allocator.Temp);
        public void SetBoneWeights(NativeArray<byte> counts, NativeArray<BoneWeight1> weights)
        {
            Counts=counts.ToArray();
            Weights=weights.ToArray();
        }
        public void GetIndices(List<int> result,int index)
        {
            result.Clear();
            result.AddRange(parts[index].indices);
        }
        public void SetIndices(int[] indices,int start,int count,MeshTopology topology,int index,int baseVertex=0)
        {
            int[] values = indices.AsSpan(start,count).ToArray();
            if (baseVertex!=0) for(int i=0;i<count;i++) values[i]+=baseVertex;
            parts[index]=(topology,values);
        }
        public SubMeshDescriptor GetSubMesh(int index) => new(0,parts[index].indices.Length,parts[index].topology);
        public void SetUVs(int channel,Vector2[] values) => channels[channel]=values.ToArray();
        public void SetUVs(int channel,Vector3[] values) => channels[channel]=Array.ConvertAll(values,v=>(Vector2)v);
        public void SetUVs(int channel,Vector4[] values) => channels[channel]=Array.ConvertAll(values,v=>(Vector2)v);
        // One float32 stream per nonempty attribute. Unilacrum UV channels are pairs.
        private IEnumerable<(VertexAttribute attr,Array values,int width)> Streams()
        {
            if (vertices.Length>0) yield return (VertexAttribute.Position,vertices,3);
            if (normals.Length>0) yield return (VertexAttribute.Normal,normals,3);
            if (tangents.Length>0) yield return (VertexAttribute.Tangent,tangents,4);
            if (vertexColors.Length>0) yield return (VertexAttribute.Color,vertexColors,4);
            for (int i=0;i<8;i++) if(channels[i].Length>0) yield return (VertexAttribute.TexCoord0+i,channels[i],2);
        }
        public int vertexBufferCount => Streams().Count();
        public GraphicsBuffer GetVertexBuffer(int index)
        {
            var (_,values,width)=Streams().ElementAt(index);
            return new(values,width);
        }
        public VertexAttributeDescriptor[] GetVertexAttributes() => Streams().Select((s,i) =>
            new VertexAttributeDescriptor(s.attr, VertexAttributeFormat.Float32,s.width,i)).ToArray();
        public int GetVertexAttributeOffset(VertexAttribute attribute) => 0;
        public int GetVertexAttributeStream(VertexAttribute attribute) => Array.FindIndex(GetVertexAttributes(),a=>a.attribute == attribute);
        public VertexAttributeFormat GetVertexAttributeFormat(VertexAttribute attribute) => VertexAttributeFormat.Float32;
        public int GetVertexAttributeDimension(VertexAttribute attribute) => Streams().FirstOrDefault(a => a.attr==attribute).width;
    }

    public abstract class MeshComponent : Component
    {
        internal Mesh Asset;
        public Mesh sharedMesh { get => Asset; set => Asset=value; }
    }
    public class MeshFilter : MeshComponent {}
    public abstract partial class Renderer : MeshComponent
    {
        public bool enabled { get => gameObject.Node.RendererEnabled; set => gameObject.Node.RendererEnabled = value; }
        public Material[] sharedMaterials = [];
    }
    public partial class MeshRenderer : Renderer {}
    public partial class SkinnedMeshRenderer : Renderer
    {
        public Transform[] bones = [];
        public Transform rootBone;
        public Bounds localBounds;
        public bool updateWhenOffscreen;
        readonly List<float> weights = new();
        public float GetBlendShapeWeight(int index) => index >= weights.Count ? 0 : weights[index];
        public void SetBlendShapeWeight(int index,float value)
        {
            while(weights.Count<=index) weights.Add(0);
            weights[index] = value;
        }
    }
    public partial class Material : Object
    {
        internal string Id;
    }
}
namespace nadena.dev.ndmf
{
    public static partial class ObjectRegistry
    {
        public static void RegisterReplacedObject(UnityEngine.Object before,UnityEngine.Object after)
        {
            if (before is Mesh original && after is Mesh updated) updated.Id = original.Id;
        }
    }
}
namespace UnityEditor
{
    public class SerializedObject(UnityEngine.Object owner) : IDisposable
    {
        public UnityEngine.Object targetObject => owner;
        readonly SerializedProperty mesh = new() { objectReferenceValue = (owner as MeshComponent)?.Asset };
        public void Dispose() {}
        readonly SerializedProperty stream=new() {boolValue = (owner as Texture2D)?.streamingMipmaps ?? false};
        readonly SerializedProperty priority=new() {intValue = (owner as Texture2D)?.streamingMipmapsPriority ?? 0};
        public SerializedProperty FindProperty(string key) => key switch
        {
            "m_Mesh"=>mesh, "m_StreamingMipmaps"=>stream, "m_StreamingMipmapsPriority"=>priority, _=>null
        };
        public void ApplyModifiedPropertiesWithoutUndo()
        {
            if(owner is Texture2D tex)
            {
                tex.streamingMipmaps=stream.boolValue;
                tex.streamingMipmapsPriority=priority.intValue;
                return;
            }
            var component = (MeshComponent)owner;
            component.Asset = (Mesh)mesh.objectReferenceValue;
        }
    }
    public partial class SerializedProperty
    {
        public UnityEngine.Object objectReferenceValue;
        public string stringValue;
        public bool boolValue;
        public int intValue;
        public SerializedObject serializedObject;
        public SerializedProperty FindPropertyRelative(string key) => throw new NotSupportedException(key);
    }
}
