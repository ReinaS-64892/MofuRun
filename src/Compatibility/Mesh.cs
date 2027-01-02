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
        public bool isReadable {get;internal set;}=true;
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
            set => vertexColors = value == null ? [] : Array.ConvertAll(value,c => (Color)c);
        }
        public int vertexCount => vertices.Length;
        internal Array[] channels = Enumerable.Repeat<Array>(Array.Empty<Vector2>(),8).ToArray();
        // Parts store absolute vertex indices for the Unilacrum bridge.
        // MeshData and GetIndices(false) expose the original rebased stream.
        internal (MeshTopology topology,int[] indices)[] parts = [];
        internal int[] baseVertices=[];
        public Vector2[] uv {get=>UV2(0).ToArray();set=>SetUVs(0,value);}
        public Vector2[] uv2 {get=>UV2(1).ToArray();set=>SetUVs(1,value);}
        public Vector2[] uv3 {get=>UV2(2).ToArray();set=>SetUVs(2,value);}
        public Vector2[] uv4 {get=>UV2(3).ToArray();set=>SetUVs(3,value);}
        public Vector2[] uv5 {get=>UV2(4).ToArray();set=>SetUVs(4,value);}
        public Vector2[] uv6 {get=>UV2(5).ToArray();set=>SetUVs(5,value);}
        public Vector2[] uv7 {get=>UV2(6).ToArray();set=>SetUVs(6,value);}
        public Vector2[] uv8 {get=>UV2(7).ToArray();set=>SetUVs(7,value);}
        int[] indexBuffer;
        public int[] triangles
        {
            get=>parts.SelectMany(p=>p.indices).ToArray();
            set
            {
                indexBuffer=value.ToArray();
                parts=[(MeshTopology.Triangles,indexBuffer)];
                baseVertices=[0];
            }
        }
        public void SetSubMesh(int index,SubMeshDescriptor descriptor)
        {
            indexBuffer??=triangles;
            SetIndices(indexBuffer,descriptor.indexStart,descriptor.indexCount,descriptor.topology,index,descriptor.baseVertex);
        }
        public int subMeshCount
        {
            get => parts.Length;
            set
            {
                int first = parts.Length;
                Array.Resize(ref parts,value);
                Array.Resize(ref baseVertices,value);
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
        // MeshData.ApplyTo queries the original declarations while repopulating
        // each channel. Do not carry any of the cleared vertex data forward.
        VertexAttributeDescriptor[] retainedLayout = [];
        public void Clear(bool keepVertexLayout=true)
        {
            retainedLayout=keepVertexLayout?GetVertexAttributes():[];
            indexBuffer=null;
            pendingBoneWidth=0;
            baseVertices=[];
            vertices=[]; normals=[]; tangents=[]; vertexColors=[]; parts=[]; bindposes=[]; Counts=[]; Weights=[];
            for(int i=0;i<channels.Length;i++) channels[i]=Array.Empty<Vector2>();
            Shapes.Clear();
        }
        internal Mesh Copy()
        {
            // Plain channel data is immutable between property assignments in the build passes.
            var copy = (Mesh)MemberwiseClone();
            copy.RenewId();
            copy.Temporary=true;
            copy.channels=channels.ToArray();
            copy.parts=parts.ToArray();
            copy.baseVertices=baseVertices.ToArray();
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
        internal static Bounds BoundsOf(IEnumerable<Vector3> vertices)
        {
            using var enumerator = vertices.GetEnumerator();
            if (!enumerator.MoveNext()) return default;
            System.Numerics.Vector3 min = enumerator.Current, max = min;
            while (enumerator.MoveNext())
            {
                min=System.Numerics.Vector3.Min(min,enumerator.Current);
                max=System.Numerics.Vector3.Max(max,enumerator.Current);
            }
            return new((min+max)/2,max-min);
        }

        public void RecalculateBounds()=>bounds=BoundsOf(vertices);
        public uint GetIndexCount(int index)=>(uint)parts[index].indices.Length;
        public void GetIndices(List<int> result,int index,bool applyBaseVertex=true)
        {
            result.Clear();
            result.AddRange(parts[index].indices);
            if(!applyBaseVertex && baseVertices[index]!=0)
                for(int i=0;i<result.Count;i++)result[i]-=baseVertices[index];
        }
        public void SetIndices(int[] indices,int start,int count,MeshTopology topology,int index,int baseVertex=0)
        {
            if (index==0 && subMeshCount==0) subMeshCount=1;
            int[] values = indices.AsSpan(start,count).ToArray();
            if (baseVertex!=0) for(int i=0;i<count;i++) values[i]+=baseVertex;
            parts[index]=(topology,values);
            baseVertices[index]=baseVertex;
        }
        public SubMeshDescriptor GetSubMesh(int index)
        {
            var (topology,indices)= (parts[index].topology,parts[index].indices);
            int first=indices.Length==0 ? 0 : indices.Min();
            return new(parts.Take(index).Sum(p=>p.indices.Length),indices.Length,topology,baseVertices[index])
            {
                firstVertex=first,vertexCount=indices.Length==0 ? 0 : indices.Max()-first+1,bounds=bounds
            };
        }
        public uint GetBaseVertex(int index)=>checked((uint)baseVertices[index]);
        public int[] GetTriangles(int index,bool applyBaseVertex=true)
        {
            if(parts[index].topology!=MeshTopology.Triangles)throw new InvalidOperationException("Expected triangle topology");
            return GetIndices(index,applyBaseVertex);
        }
        public void SetTriangles(List<int> indices,int index,bool calculateBounds=true,int baseVertex=0)=>
            SetTriangles(indices.ToArray(),index,calculateBounds,baseVertex);
        public void SetTriangles(int[] indices,int index,bool calculateBounds=true,int baseVertex=0)
        {
            SetIndices(indices,0,indices.Length,MeshTopology.Triangles,index,baseVertex);
            if(calculateBounds)RecalculateBounds();
        }
        public void SetUVs(int channel,Vector2[] values) => channels[channel]=values.ToArray();
        public void SetUVs(int channel,Vector3[] values) => channels[channel]=values.ToArray();
        public void SetUVs(int channel,Vector4[] values) => channels[channel]=values.ToArray();
        internal IEnumerable<Vector2> UV2(int channel)=>channels[channel] switch
        {
            Vector3[] v=>v.Select(x=>new Vector2(x.x,x.y)),
            Vector4[] v=>v.Select(x=>new Vector2(x.x,x.y)),
            Vector2[] v=>v,
            _=>throw new NotSupportedException()
        };
        IEnumerable<Vector4> UV4(int channel)=>channels[channel] switch
        {
            Vector2[] v=>v.Select(x=>new Vector4(x.x,x.y)),
            Vector3[] v=>v.Select(x=>new Vector4(x.x,x.y,x.z)),
            Vector4[] v=>v,
            _=>throw new NotSupportedException()
        };
        public void GetUVs(int channel,List<Vector2> values){values.Clear();values.AddRange(UV2(channel));}
        public void GetUVs(int channel,List<Vector3> values){values.Clear();values.AddRange(UV4(channel).Select(v=>new Vector3(v.x,v.y,v.z)));}
        public void GetUVs(int channel,List<Vector4> values){values.Clear();values.AddRange(UV4(channel));}
        // Keep all float attributes in one interleaved stream for the build tools.
        private IEnumerable<(VertexAttribute attr,Array values,int width)> Streams()
        {
            if (vertices.Length>0) yield return (VertexAttribute.Position,vertices,3);
            if (normals.Length>0) yield return (VertexAttribute.Normal,normals,3);
            if (tangents.Length>0) yield return (VertexAttribute.Tangent,tangents,4);
            if (vertexColors.Length>0) yield return (VertexAttribute.Color,vertexColors,4);
            for (int i=0;i<8;i++) if(channels[i].Length>0) yield return (VertexAttribute.TexCoord0+i,channels[i],channels[i] switch {Vector4[]=>4,Vector3[]=>3,_=>2});
        }
    }

    public abstract class MeshComponent : Component
    {
        internal Mesh Asset;
        public Mesh sharedMesh { get => Asset; set => Asset=value; }
    }
    public class MeshFilter : MeshComponent
    {
        public Mesh mesh
        {
            get { if(Asset && !Asset.Temporary)Asset=Asset.Copy(); return Asset; }
            set=>Asset=value;
        }
    }
    public enum MotionVectorGenerationMode { Camera, Object, ForceNoMotion }
    public abstract partial class Renderer : MeshComponent
    {
        public MotionVectorGenerationMode motionVectorGenerationMode=MotionVectorGenerationMode.Object;
        public RayTracingMode rayTracingMode=RayTracingMode.DynamicTransform;
        public bool staticShadowCaster;
        public uint renderingLayerMask=1;
        public int rendererPriority,sortingLayerID,sortingOrder;
        [SerializeField] Bounds? overriddenBounds;
        public Bounds localBounds
        {
            get=>overriddenBounds ?? (this is MeshRenderer ? GetComponent<MeshFilter>()?.sharedMesh?.bounds : null) ?? default;
            set=>overriddenBounds=value;
        }
        bool auxiliaryEnabled=true;
        bool Embedded => this is MeshRenderer or SkinnedMeshRenderer && gameObject.Node.MeshId.Length!=0;
        internal bool OutputEnabled=>auxiliaryEnabled;
        public virtual Bounds bounds=>this is MeshRenderer && GetComponent<MeshFilter>()?.sharedMesh is {} mesh
            ? mesh.bounds.Transform(transform.localToWorldMatrix) : new Bounds(transform.position,Vector3.zero);
        public bool enabled
        {
            get => Embedded ? gameObject.Node.RendererEnabled : auxiliaryEnabled;
            set
            {
                if(Embedded)gameObject.Node.RendererEnabled=value;
                else auxiliaryEnabled=value;
            }
        }
        // A newly attached renderer has one unassigned material slot.
        // Imported renderers replace the array with the authored slots.
        public Material[] sharedMaterials = [null];
        public Material sharedMaterial
        {
            get=>sharedMaterials.FirstOrDefault();
            set {if(sharedMaterials.Length==0)sharedMaterials=[value];else sharedMaterials[0]=value;}
        }
        public Material material
        {
            get {if(sharedMaterial is {Imported:true} source)sharedMaterial=new Material(source); return sharedMaterial;}
            set=>sharedMaterial=value;
        }
    }
    public partial class MeshRenderer : Renderer {}
    public partial class SkinnedMeshRenderer : Renderer
    {
        public Transform[] bones = [];
        public Transform rootBone;
        public override Bounds bounds=>localBounds.Transform((rootBone?rootBone:transform).localToWorldMatrix);
        public bool updateWhenOffscreen;
        readonly List<float> weights = new();
        internal void CopyWeightsFrom(SkinnedMeshRenderer source)
        {
            if(weights.SequenceEqual(source.weights))return;
            weights.Clear();
            weights.AddRange(source.weights);
        }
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
namespace UnityEngine
{
    public struct BoneWeight
    {
        public int boneIndex0,boneIndex1,boneIndex2,boneIndex3;
        public float weight0,weight1,weight2,weight3;
    }
    public partial class Mesh
    {
        public BoneWeight[] boneWeights
        {
            get
            {
                // BoneWeight is the legacy four-influence view. Keep the
                // full variable-length stream intact for GetAllBoneWeights.
                var result=new BoneWeight[Counts.Length];
                int next=0;
                for(int i=0;i<Counts.Length;i++)
                {
                    BoneWeight1 At(int j)=>j>=Counts[i]?default:Weights[next+j];
                    result[i]=new BoneWeight
                    {
                        boneIndex0=At(0).boneIndex, weight0=At(0).weight,
                        boneIndex1=At(1).boneIndex, weight1=At(1).weight,
                        boneIndex2=At(2).boneIndex, weight2=At(2).weight,
                        boneIndex3=At(3).boneIndex, weight3=At(3).weight
                    };
                    next+=Counts[i];
                }
                return result;
            }
            set
            {
                Counts = new byte[value.Length];
                var list = new List<BoneWeight1>();
                for(int i=0;i<value.Length;i++)
                {
                    var w=value[i];
                    void Add(int index,float weight)
                    {
                        if(weight==0) return;
                        Counts[i]++;
                        list.Add(new(){boneIndex=index,weight=weight});
                    }
                    Add(w.boneIndex0,w.weight0); Add(w.boneIndex1,w.weight1);
                    Add(w.boneIndex2,w.weight2); Add(w.boneIndex3,w.weight3);
                }
                Weights=list.ToArray();
            }
        }
    }
}
