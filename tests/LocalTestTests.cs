using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class LocalTestTests
{
    const string Texture="059b3049f42e452bb3dd650734f72d27";
    const string Material="9488e01959524d16a728cad0a8e357a0";
    const string Script="38f29898bf584444933379d2d191fc45";
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var root=HumanoidTests.Model();
        root.AddMonoBehaviour(Script,("joint",root.Find("Pelvis").TransformReference));
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        check(run(root.Scene,true,[]).Roots.Single().Components.Any(c=>c.ScriptReference?["guid"].Scalar==Script),
            "Normal build retains unrecognized scripts");
        run(root.Scene,false,["--project-components"]);
        var test=new MofuRun.Build(root.Scene);
        test.Run(null,localTest:true);
        check(!test.Output.Nodes.SelectMany(n=>n.Components).Any() &&
            test.Output.Roots.Single().Snapshots.ContainsKey("AvatarDescriptor"),"Local Test player components");
        check(MofuRun.SceneBinding.BindingName("TTT:Image/1\\A")=="TTT_Image_1_A","generated texture label");
    }

    // Optional end-to-end check. Use only the shader sources and notices from
    // the specified OSS package. The avatar, material and pixels are synthetic.
    internal static void Write(DirectoryInfo dir,string package,Action<bool,string> check)
    {
        string shader=Path.Combine(package,"Shader");
        var project=dir.CreateSubdirectory("Test Project");
        var assets=project.CreateSubdirectory("Assets");
        var target=project.CreateSubdirectory("Packages/jp.lilxyzw.liltoon");
        void Copy(string relative)
        {
            string to=Path.Combine(target.FullName,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(Path.Combine(package,relative),to);
        }
        Copy("LICENSE");
        if(File.Exists(Path.Combine(package,"Third Party Notices.md")))Copy("Third Party Notices.md");
        foreach(var file in new[]{"lts.shader","lts.shader.meta","ltspass_opaque.shader"}) Copy("Shader/"+file);
        foreach(var file in Directory.EnumerateFiles(Path.Combine(shader,"Includes"),"*",SearchOption.AllDirectories))
            Copy(Path.GetRelativePath(package,file));

        var root=HumanoidTests.Model();
        var scene=root.Scene;
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text("test-only")));
        var tri=root.CreateChild("Triangle");
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2],null,null,null,
            [Vector2.Zero,Vector2.UnitX,Vector2.UnitY],[3],null);
        scene.AddTexture(Texture,"Pixel",64,64,new byte[64*64*4]);
        scene.AddExternalMaterial("cloth",Material,2100000);
        tri.MeshId="mesh";
        tri.MaterialId="cloth";
        tri.SetDeformation([new(root.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],[],root.Id);
        root.CreateChild("Blend").AddMonoBehaviour("7b5e27557115fba48af3b6f21c474f1c",
            ("TargetTexture",Mapping(("SelectTexture",Reference(2800000,Texture,3)))),
            ("Color",Mapping(("g",Text("1")))));
        var guid=File.ReadLines(Path.Combine(shader,"lts.shader.meta")).Single(s=>s.StartsWith("guid: "))[6..].Trim();
        string mat=Path.Combine(assets.FullName,"cloth.mat");
        File.WriteAllText(mat+".meta","guid: "+Material+"\n");
        File.WriteAllText(mat,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!21 &2100000
            Material:
              m_Name: Cloth
              m_Shader: {fileID: 4800000, guid: {{guid}}, type: 3}
              m_SavedProperties:
                m_TexEnvs:
                - _MainTex:
                    m_Texture: {fileID: 2800000, guid: {{Texture}}, type: 3}
                    m_Scale: {x: 1, y: 1}
                    m_Offset: {x: 0, y: 0}
                m_Colors:
                - _Color: {r: 1, g: 1, b: 1, a: 1}
            """);
        string input=Path.Combine(dir.FullName,"input.ulac");
        using(var f=File.Create(input))ScenePackage.Write(f,scene);
        File.WriteAllText(input+".licenses.txt","test notice");
        string output=Path.Combine(dir.FullName,"Local Test.vrca");
        int Build(bool replace=false,string source=null,string destination=null)
        {
            var script=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../write-local-test.sh"));
            var info=new ProcessStartInfo(script){UseShellExecute=false};
            if(replace)info.ArgumentList.Add("--replace");
            foreach(string option in new[]{project.FullName,source??input,destination??output,"--trace-and-optimize"})
                info.ArgumentList.Add(option);
            using var p=Process.Start(info);
            p.WaitForExit();
            return p.ExitCode;
        }
        check(Build()==0 && new FileInfo(output).Length>0 && File.ReadAllText(output+".licenses.txt").StartsWith("test notice"),
            "Local Test writer and notices");
        check(Build()!=0,"Local Test must not overwrite a previous avatar");
        byte[] first=File.ReadAllBytes(output);
        string notices=File.ReadAllText(output+".licenses.txt");
        string link=Path.Combine(dir.FullName,"link.vrca");
        File.CreateSymbolicLink(link,output);
        File.CreateSymbolicLink(link+".licenses.txt",output+".licenses.txt");
        check(Build(true,destination:link)!=0 && new FileInfo(link).LinkTarget==output,"Protect linked outputs");
        File.Delete(link);
        File.Delete(link+".licenses.txt");
        string broken=Path.Combine(dir.FullName,"bad.ulac");
        File.WriteAllText(broken,"invalid");
        check(Build(true,broken)!=0 && first.SequenceEqual(File.ReadAllBytes(output)) &&
            File.ReadAllText(output+".licenses.txt")==notices,"Failed replacement retains previous avatar and notices");
        File.WriteAllText(input+".licenses.txt","updated notice");
        check(Build(true)==0 && new FileInfo(output).Length>0 &&
            File.ReadAllText(output+".licenses.txt").StartsWith("updated notice") &&
            dir.EnumerateFiles("*.vrca").Single().FullName==output && !dir.EnumerateDirectories(".mofurun.*").Any(),
            "Replace the same Local Test slot and clean up staging");
    }
}
