// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using GokouKotori.FBXUVTextureTransfer;
using net.puk06.TexStackEditor;
using net.rs64.TexTransTool.MultiLayerImage;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static PackageTests;

internal static class TransferTests
{
    const string Prefab = "5aa70d7934d74e63b9f906f190b0fd21";
    const string Mesh = "0734066019e24a7285b3a767bdd7e974";
    const string Image = "886888ab711d4aad906ea1ba475723aa";
    const string Hash = "d88125bcf41d6bb2480c4fb19682165ab054ed1f8cbc952d08acf0cf9adf8636";

    static ComponentValue Point(string x,string y) => Mapping(("x",Text(x)),("y",Text(y)));
    static ComponentValue Region()
    {
        var a=Point("0","0"); var b=Point("1","0"); var c=Point("1","1"); var d=Point("0","1");
        return Mapping(("mesh",Reference(4300000,Mesh,2)),("meshHash",Text(Hash)),
            ("bounds",Mapping(("maxU",Text("1")),("maxV",Text("1")))),
            ("triangles",Sequence(Mapping(("index",Text("0")),("a",a),("b",b),("c",c)),
                                  Mapping(("index",Text("1")),("a",a),("b",c),("c",d)))));
    }

    internal static void Verify(DirectoryInfo dir,Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var folder=dir.CreateSubdirectory("fbxuv").FullName;
        var file=Path.Combine(folder,"Quad.asset");
        File.WriteAllText(file+".meta","guid: "+Mesh+"\n");
        float[] vertices=[0,0,0,0,0, 1,0,0,1,0, 1,1,0,1,1, 0,1,0,0,1];
        var bytes=Convert.ToHexString(System.Runtime.InteropServices.MemoryMarshal.AsBytes(vertices.AsSpan()));
        File.WriteAllText(file,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!43 &4300000
            Mesh:
              m_Name: Quad
              m_VertexData:
                m_VertexCount: 4
                m_Channels:
                - {stream: 0, offset: 0, format: 0, dimension: 3}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {stream: 0, offset: 12, format: 0, dimension: 2}
                _typelessdata: {{bytes}}
              m_IndexBuffer: 000001000200000002000300
              m_SubMeshes:
              - {firstByte: 0, indexCount: 6, topology: 0}
            """);
        var prefab=Path.Combine(folder,"Source.prefab");
        File.WriteAllText(prefab+".meta","guid: "+Prefab+"\n");
        File.WriteAllText(prefab,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!1 &100
            GameObject:
              m_Name: Source
              m_Component:
              - component: {fileID: 101}
              - component: {fileID: 102}
              - component: {fileID: 103}
              m_IsActive: 1
            --- !u!4 &101
            Transform:
              m_GameObject: {fileID: 100}
              m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
              m_LocalPosition: {x: 0, y: 0, z: 0}
              m_LocalScale: {x: 1, y: 1, z: 1}
              m_Children: []
              m_Father: {fileID: 0}
            --- !u!33 &102
            MeshFilter:
              m_GameObject: {fileID: 100}
              m_Mesh: {fileID: 4300000, guid: {{Mesh}}, type: 2}
            --- !u!23 &103
            MeshRenderer:
              m_GameObject: {fileID: 100}
              m_Materials: []
            """);
        foreach (var kind in new[]{"general","makeup","eye","body"})
        foreach (var tse in new[]{true,false})
        {
            var scene=kind=="body" ? HumanoidTests.Model().Scene : TexTransTests.Avatar(32,32);
            const string cloth="a1c7e45e86cc43be91c0c7839c072797";
            if(kind=="body")
            {
                scene.AddTexture(TexTransTests.Target,"Base",32,32,new byte[32*32*4]);
                scene.AddMaterial(cloth,System.Numerics.Vector3.One,
                    [new(TexTransTests.Target,"DiffuseColor","","",System.Numerics.Matrix3x2.Identity,embedded:true)]);
            }
            byte[] pixels=new byte[32*32*4];
            for(int i=0;i<1024;i++)
            {
                pixels[i*4+1]=(byte)(i%32<16 ? 128 : 220);
                pixels[i*4+2]=(byte)(i/32<16 ? 48 : 180);
                pixels[i*4+3]=255;
            }
            const string makeup="ac6f9a9a19d14651a44d569ef039c5ee";
            if(kind!="makeup") scene.AddTexture(Image,"UV source",32,32,pixels);
            var target=Reference(2800000,TexTransTests.Target,3);
            var root=scene.Roots.Single();
            root.AddSnapshot(new("AvatarDescriptor","VRCAvatarDescriptor",[]));
            var surface=root.CreateChild(kind=="body" ? "Surface" : "Quad");
            surface.AddComponent(33,"MeshFilter",("m_Mesh",Reference(4300000,Mesh,2)));
            surface.AddComponent(23,"MeshRenderer",("m_Materials",Sequence(Reference(2100000,cloth,2))));
            var stack=root.CreateChild("Stack");
            var layer=stack.CreateChild("Transfer");
            if(tse)
            {
                stack.AddMonoBehaviour(Script<TSELayerStack>(),("TargetTexture",target));
                layer.AddMonoBehaviour(Script<TSEExternalToolLayer>());
            }
            else
            {
                stack.AddMonoBehaviour(Script<MultiLayerImageCanvas>(),("TargetTexture",Mapping(("SelectTexture",target))));
                layer.AddMonoBehaviour(Script<ExternalToolAsLayer>());
            }
            if (kind=="eye")
            {
                ComponentValue Eye(string path) => Mapping(("rendererPath",Text(path)),("region",Region()));
                layer.AddMonoBehaviour(Script<FBXUVEyeTextureTransferLayer>(),
                    ("sourceModelOrPrefab",Reference(100,Prefab,3)),("targetModelOrPrefab",root.GameObjectReference),
                    ("sourceTexture",Reference(2800000,Image,3)),
                    ("eyes",Sequence(Mapping(("name",Text("Eye")),("pupilMode",Text("1")),
                        ("iris",Eye("")),("target",Eye("Quad"))))));
            }
            else if(kind=="body")
            {
                layer.AddMonoBehaviour(Script<FBXUVBodyOverlayTransferLayer>(),
                    ("sourceModelOrPrefab",root.GameObjectReference),("targetModelOrPrefab",root.GameObjectReference),
                    ("overlayTexture",Reference(2800000,Image,3)),("sourceBodyTexture",target),("alignNipples",Text("0")));
            }
            else if (kind=="makeup")
            {
                ComponentValue Anchor(string x,string y) => Mapping(("name",Text(x+y)),("sourceUv",Point(x,y)),("targetUv",Point(x,y)));
                layer.AddMonoBehaviour(Script<FBXUVMakeupTransferLayer>(),
                    ("sourceModelOrPrefab",Reference(100,Prefab,3)),("targetModelOrPrefab",root.GameObjectReference),
                    ("makeupTexture",Reference(2800000,makeup,3)),("sourceRegion",Region()),("targetRegion",Region()),
                    ("landmarks",Sequence(Anchor("0","0"),Anchor("0","1"),Anchor("1","0"),Anchor("1","1"))));
            }
            else layer.AddMonoBehaviour(Script<FBXUVTextureTransferLayer>(),
                ("sourceModelOrPrefab",Reference(100,Prefab,3)),("targetModelOrPrefab",root.GameObjectReference),
                ("triangleShader",Reference(4800000,"6325fb63fd088ee4b8b8738c496c13ee",3)),
                ("pixelProcessShader",Reference(7200000,"64ab804115e48cc45bfe650518628833",3)),
                ("defaultSourceTexture",Reference(2800000,Image,3)),
                ("regionBindings",Sequence(Mapping(("name",Text("quad")),("enabled",Text("1")),
                    ("sourceRegion",Region()),("targetRegion",Region()),("orientation",Text("2"))))));
            if (kind=="makeup")
            {
                // The same four quadrants in a top-down RGBA PNG.
                var png=Path.Combine(folder,"Makeup.png");
                File.WriteAllBytes(png,Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAOElEQVR4nO3OMQEAIAwDsElCIqKQMy9DRA84cuRP1T4T6ZCAgICAgIDAB4E1kQ4JCAgICAgIvA5czRl8efQkR8gAAAAASUVORK5CYII="));
                void Alpha(int usage) => File.WriteAllText(png+".meta",
                    $"guid: {makeup}\nTextureImporter:\n  alphaUsage: {usage}\n  textureCompression: 0\n");
                Alpha(0);
                run(scene,false,["--assets",folder]);
                Alpha(1);
            }
            if (kind=="general")
            {
                // The serialized regions must still match the mesh used by the renderer.
                string valid=File.ReadAllText(file);
                try
                {
                    File.WriteAllText(file,valid.Replace("000001000200000002000300","000002000100000002000300"));
                    run(scene,false,["--assets",folder]);
                }
                finally { File.WriteAllText(file,valid); }
            }
            var output=run(scene,true,["--assets",folder]);
            NdmfExecutionTests.VerifyPasses(check,nadena.dev.ndmf.vrchat.VRChatPlatform.Instance,!tse,
                typeof(FBXUVTextureTransferLayer),tse ? typeof(TSELayerStack) : typeof(MultiLayerImageCanvas));
            check(!output.Nodes.SelectMany(n=>n.Components).Any(MofuRun.ScriptCatalog.IsBuildScript),"FBXUV cleanup");
            var result=TexTransTests.Surface(run(output,true,[]));
            check(result.Width==32 && result.Height==32,"FBXUV canvas dimensions");
            var actual=result.Rgba32.ToArray();
            foreach (int y in new[]{4,27})
            foreach (int x in new[]{4,27})
            {
                int at=4*(y*32+x), expected=4*(y*32+(kind=="general" ? 31-x : x));
                check(Enumerable.Range(0,4).All(c=>Math.Abs(actual[at+c]-pixels[expected+c])<=2),
                    $"FBXUV {kind} tse={tse} ({x},{y}): {BitConverter.ToString(actual,at,4)}");
            }
        }
    }
}
