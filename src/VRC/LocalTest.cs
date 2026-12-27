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
    // Resolve the other slots before TTT runs even when a preview must
    // leave a cubemap or missing Texture2D at its shader default.
    readonly bool previewMaterials;
    int missingPreviewImages,previewCubemaps;

    // Local Test is opt-in. Normal .ulac builds never invoke a shader compiler.
    // Use Unilacrum's material importer with the values AFTER the NDMF passes,
    // including texture IDs that have no corresponding source file.
    internal string CompileLocalTest()
    {
        var root=Root.Node;
        if(root.HumanoidAvatar==null)throw new InvalidDataException("Local Test requires a Humanoid avatar.");
        if(!root.Snapshots.ContainsKey("Animator.avatar"))throw new InvalidDataException("Local Test requires a compiled Humanoid rig.");
        if(!root.Snapshots.ContainsKey("AvatarDescriptor"))throw new InvalidDataException("Local Test requires an AvatarDescriptor.");
        if(missingPreviewImages+previewCubemaps>0)
            Console.Error.WriteLine($"Local Test used shader defaults for {missingPreviewImages+previewCubemaps} texture slot(s) ({missingPreviewImages} missing Texture2D, {previewCubemaps} unsupported cubemap).");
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
        string TextureId(V pointer)
        {
            if(Field(pointer,"texture") is {} id)return id.Scalar;
            var link=new ResourceReference(pointer);
            if(link.IsLocal || link.IsNull)throw new InvalidDataException("Invalid particle texture reference.");
            return ReadTextureAsset(link.Guid,link.FileId);
        }
        var lilToon=new LilToon(Scene,package,guid=>resourceFiles[guid],TextureId,Compile);
        var snapshots=Scene.Nodes.SelectMany(n=>n.Snapshots.Values).ToArray();
        var particles=snapshots.Where(s=>s.TypeName=="ParticleSystemRenderer")
            .SelectMany(s=>s.Fields.Rows("m_Materials")).Select(f=>f.GetValue<string>()).ToHashSet();
        particles.ExceptWith(Scene.Nodes.SelectMany(n=>n.MaterialIds));
        particles.ExceptWith(snapshots.Where(s=>s.TypeName!="ParticleSystemRenderer")
            .SelectMany(s=>s.Fields.Rows("m_Materials")).Select(f=>f.GetValue<string>()));
        int previews=0,fur=0;
        foreach(var material in Scene.Materials.Values.ToArray())
        {
            root.Snapshots.TryGetValue("AvatarMaterial."+material.Id,out var data);
            string guid=data!=null && root.Snapshots.TryGetValue(data.Fields.TextOf("shader"),out var shader)
                ? shader.Fields.TextOf("guid") : "";
            bool projectShader=resourceFiles.TryGetValue(guid,out var path) && Path.GetDirectoryName(path)==package;
            if(material.External==null || data==null && !particles.Contains(material.Id))
                throw new NotSupportedException("Local Test expects resolved project materials.");
            if(!projectShader && !particles.Contains(material.Id))
                throw new NotSupportedException("Expected a lilToon shader under Packages/jp.lilxyzw.liltoon/Shader.");
            var fields=data!=null ? LocalMaterialFields(data,guid) : MaterialFields(material.External);
            if(Field(fields,"m_SavedProperties")==null)
                throw new NotSupportedException("Missing project particle material properties.");
            Scene.DetachExternalMaterial(material.Id);
            if(data!=null)root.RemoveSnapshot(data);
            if(projectShader)
            {
                if(lilToon.Material(material.Id,fields,previewFur:true))fur++;
            }
            else
            {
                lilToon.PreviewParticleMaterial(material.Id,fields);
                previews++;
            }
        }
        if(previews!=0)Console.Error.WriteLine($"Local Test used an unlit particle preview for {previews} material(s). Custom shader effects are not included.");
        if(fur!=0)Console.Error.WriteLine($"Local Test compiled the base surface and shadows for {fur} Fur material(s). Geometry shader strands are not included.");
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
            ("m_ValidKeywords",V.Sequence(fields.Rows("m_ValidKeywords").Select(k=>V.Text(k.GetValue<string>())).ToArray())),
            ("disabledShaderPasses",RawValue(material["disabledShaderPasses"])),
            ("stringTagMap",V.Mapping(fields.Rows("stringTagMap").Select(p=>
                (p.Children.TextOf("first"),RawValue(p["second"]))).ToArray())),
            ("m_SavedProperties",V.Mapping(
                ("m_Floats",Pairs("m_Floats")),("m_Ints",Pairs("m_Ints")),("m_Colors",Pairs("m_Colors")),
                ("m_TexEnvs",V.Sequence(fields.Rows("textureSlots").Select(Slot).ToArray())))));
    }
}
