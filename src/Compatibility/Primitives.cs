using System;

namespace UnityEngine;

public enum PrimitiveType {Sphere,Capsule,Cylinder,Cube,Plane,Quad}

public partial class GameObject
{
    public static GameObject CreatePrimitive(PrimitiveType type)
    {
        if(type!=PrimitiveType.Cube)throw new NotSupportedException("Primitive "+type);
        var result=new GameObject("Cube");
        var mesh=new Mesh {name="Cube",vertices=new Vector3[24],normals=new Vector3[24]};
        var uv=new Vector2[24];
        var indices=new int[36];
        Vector3[] normals=[Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back];
        for(int i=0;i<6;i++)
        {
            int start=i*4;
            var normal=normals[i];
            var up=normal.y==0 ? Vector3.up : Vector3.forward;
            var right=Vector3.Cross(up,normal);
            for(int j=0;j<4;j++)
            {
                uv[start+j]=new Vector2(j%2,j/2);
                mesh.vertices[start+j]=(normal+right*(j%2*2-1)+up*(j/2*2-1))*.5f;
                mesh.normals[start+j]=normal;
            }
            int[] triangles=[0,1,2,2,1,3];
            for(int j=0;j<6;j++)indices[i*6+j]=start+triangles[j];
        }
        mesh.uv=uv;
        mesh.triangles=indices;
        mesh.RecalculateBounds();
        result.AddComponent<MeshFilter>().sharedMesh=mesh;
        result.AddComponent<MeshRenderer>().sharedMaterial=new Material(Shader.Find("Standard"));
        result.AddComponent<BoxCollider>();
        return result;
    }
}
