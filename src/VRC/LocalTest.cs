using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Local Test is opt-in. Normal .ulac builds never invoke a shader compiler.
    // Use Unilacrum's material importer with the values AFTER the NDMF passes,
    // including texture IDs that have no corresponding source file.
    internal string CompileLocalTest()
    {
        var root=Root.Node;
        if(root.HumanoidAvatar==null || !root.Snapshots.ContainsKey("Animator.avatar") ||
            !root.Snapshots.ContainsKey("AvatarDescriptor"))
            throw new InvalidDataException("Local Test requires a Humanoid avatar with a rig and descriptor.");
        if(Scene.Materials.Count==0)
            throw new InvalidDataException("Local Test requires at least one lilToon material.");
        if(root.Snapshots.TryGetValue("PipelineManager",out var pipeline))root.RemoveSnapshot(pipeline);
        string package=Path.Combine(assetRoot,"Packages","jp.lilxyzw.liltoon","Shader");
        string licenses=null;
        void Compile(string folder,int count)
        {
            var uni=Environment.GetEnvironmentVariable("Uni") ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Unilacrum");
            var script=Path.Combine(uni,"checks","LocalAvatar","LilToon","compile.sh");
            if(!Path.IsPathFullyQualified(script) || !File.Exists(script))
                throw new FileNotFoundException("Set Uni to the absolute path of the Unilacrum checkout.");
            var info=new ProcessStartInfo("bash"){UseShellExecute=false};
            info.ArgumentList.Add(script);
            info.ArgumentList.Add(folder);
            info.ArgumentList.Add(count.ToString(Invariant));
            Console.Error.WriteLine($"Compiling {count} lilToon D3D11 variant pairs.");
            using var process=Process.Start(info) ?? throw new IOException("Cannot start the Unilacrum shader compiler.");
            process.WaitForExit();
            if(process.ExitCode!=0)throw new InvalidDataException("Local Test shader compilation failed.");
            licenses=File.ReadAllText(Path.Combine(folder,"licenses.txt"));
        }
        // Unilacrum also uses the display name as a binding file name. A
        // generated TTT texture can have a label containing a path separator.
        foreach(var texture in Scene.Data.Textures)
            texture.Name=BindingName(texture.Name);
        var lilToon=new LilToon(Scene,package,guid=>resourceFiles[guid],ptr=>ptr["texture"].Scalar,Compile);
        foreach(var material in Scene.Materials.Values.ToArray())
        {
            if(material.External==null || !root.Snapshots.TryGetValue("AvatarMaterial."+material.Id,out var data))
                throw new NotSupportedException("Local Test expects resolved project lilToon materials.");
            if(!root.Snapshots.TryGetValue(data.Fields.TextOf("shader"),out var shader) ||
                !resourceFiles.TryGetValue(shader.Fields.TextOf("guid"),out var path) || Path.GetDirectoryName(path)!=package)
                throw new NotSupportedException("Expected a lilToon shader under Packages/jp.lilxyzw.liltoon/Shader.");
            var fields=LocalMaterialFields(data,shader.Fields.TextOf("guid"));
            Scene.DetachExternalMaterial(material.Id);
            root.RemoveSnapshot(data);
            lilToon.Material(material.Id,fields);
        }
        lilToon.Build();
        return licenses;
    }

    internal static string BindingName(string name) => name is "." or ".." ? "" :
        name.Replace('/','_').Replace('\\','_').Replace(':','_').Replace('\0','_');

    static V LocalMaterialFields(ObjectSnapshot material,string guid)
    {
        var fields=material.Fields;
        V Pairs(string key)=>V.Sequence(fields.Rows(key).Select(p=>
            V.Mapping((p.Children.TextOf("first"),RawValue(p["second"])))).ToArray());
        V Slot(F slot)
        {
            var id=slot.Children.TextOf("texture");
            var pointer=V.Mapping(("fileID",V.Text(id.Length==0?"0":"1")),("texture",V.Text(id)));
            return V.Mapping((slot.Children.TextOf("property"),V.Mapping(
                ("m_Texture",pointer),("m_Scale",RawValue(slot["m_Scale"])),("m_Offset",RawValue(slot["m_Offset"])))));
        }
        return V.Mapping(("m_Name",V.Text(fields.TextOf("name"))),
            ("m_Shader",V.Reference(4800000,guid,3)),
            ("m_CustomRenderQueue",RawValue(material["queue"])),
            ("m_LightmapFlags",RawValue(material["m_LightmapFlags"])),
            ("m_EnableInstancingVariants",RawValue(material["m_EnableInstancingVariants"])),
            ("m_DoubleSidedGI",RawValue(material["m_DoubleSidedGI"])),
            ("disabledShaderPasses",RawValue(material["disabledShaderPasses"])),
            ("stringTagMap",V.Mapping(fields.Rows("stringTagMap").Select(p=>
                (p.Children.TextOf("first"),RawValue(p["second"]))).ToArray())),
            ("m_SavedProperties",V.Mapping(
                ("m_Floats",Pairs("m_Floats")),("m_Ints",Pairs("m_Ints")),("m_Colors",Pairs("m_Colors")),
                ("m_TexEnvs",V.Sequence(fields.Rows("textureSlots").Select(Slot).ToArray())))));
    }
}
