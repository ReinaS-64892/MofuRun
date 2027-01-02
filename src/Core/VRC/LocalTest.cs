using System;
using System.Collections.Generic;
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
    // Preserve unsupported cubemap links alongside other slots through TTT.
    // Strict export rejects remaining links. Previews use shader defaults.
    readonly bool captureCubemapReferences;

    // Direct CLI runs need the same checkout as Directory.Build.props. Look
    // relative to the installed executable, never the input or working directory.
    internal static string RepositoryDirectory(string baseDirectory)
    {
        for(var dir=new DirectoryInfo(baseDirectory);dir!=null;dir=dir.Parent)
            if(File.Exists(Path.Combine(dir.FullName,"MofuRun.slnx")))return dir.FullName;
        return null;
    }

    internal static string UnilacrumDirectory(string? configured,string baseDirectory,string home)=>
        !string.IsNullOrEmpty(configured)?configured:
        File.Exists(Path.Combine(baseDirectory,"checks","LocalAvatar","local-test.json"))?baseDirectory:
        Path.Combine(RepositoryDirectory(baseDirectory)??home,"Unilacrum");

    internal static string LocalAvatarDirectory=>Path.Combine(
        UnilacrumDirectory(Environment.GetEnvironmentVariable("Uni"),AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),"checks","LocalAvatar");

    // Normal .ulac builds never invoke a shader compiler.
    // Use Unilacrum's material importer with the values AFTER the NDMF passes,
    // including texture IDs that have no corresponding source file.
    internal string CompileAvatarMaterials(bool previewShaders,bool localTest,bool surfaceShaders,Action<string,string,float> progress=null,bool mobile=false,
        Unilacrum.AssetBundle.AvatarProfile ios=null)
    {
        var root=Root.Node;
        bool allowApproximation=localTest || previewShaders;
        string mode=localTest?"Local Test":"Avatar export";
        if((localTest || !mobile) && root.HumanoidAvatar==null)throw new InvalidDataException($"{mode} requires a Humanoid avatar.");
        if((localTest || !mobile) && !root.Snapshots.ContainsKey("Animator.avatar"))throw new InvalidDataException($"{mode} requires a compiled Humanoid rig.");
        if(!root.Snapshots.ContainsKey("AvatarDescriptor"))throw new InvalidDataException($"{mode} requires an AvatarDescriptor.");
        if(Scene.Materials.Count==0)
            throw new InvalidDataException($"{mode} requires at least one material.");
        if(localTest && root.Snapshots.TryGetValue("PipelineManager",out var pipeline))root.RemoveSnapshot(pipeline);
        string licenses=null;
        var snapshots=Scene.Nodes.SelectMany(n=>n.Snapshots.Values).ToArray();
        LilToonUpload upload=null;
        var invalidVariants=localTest && previewShaders ? new System.Collections.Generic.HashSet<int>() : null;
        void Compile(string folder,int count)
        {
            upload?.OptimizeInputs(folder);
            void Report(int done)=>progress("Shaders",$"D3D11 variants {done}/{count}",.75f+.14f*done/count);
            Console.Error.WriteLine($"Compiling {count} D3D11 variants.");
            licenses=NativeShaderCompiler.Compile(folder,count,invalidVariants,progress==null?null:Report);
        }
        // Unilacrum also uses the display name as a binding file name. A
        // generated TTT texture can have a label containing a path separator.
        foreach(var texture in Scene.Data.Textures)
            texture.Name=BindingName(texture.Name);
        string TextureId(V pointer)
        {
            if(Field(pointer,"texture") is {} id)return id.Scalar;
            var link=new ResourceReference(pointer);
            if(link.IsLocal || link.IsNull)throw new InvalidDataException("Invalid preview texture reference.");
            return ReadTextureAsset(link.Guid,link.FileId);
        }
        string RenderTargetId(V pointer)
        {
            if(Field(pointer,"guid")==null)return null;
            var link=new ResourceReference(pointer);
            return link.Guid!=null && resourceFiles.TryGetValue(link.Guid,out var file) &&
                file.EndsWith(".renderTexture",StringComparison.OrdinalIgnoreCase)?ProjectRenderTarget(file,link):null;
        }
        var shaderCompiler=new ShaderLabCompiler(Scene,guid=>resourceFiles[guid],TextureId,Compile,RenderTargetId);
        var particles=snapshots.Where(s=>s.TypeName=="ParticleSystemRenderer")
            .SelectMany(s=>s.Fields.Rows("m_Materials")).Select(f=>f.GetValue<string>()).ToHashSet();
        particles.ExceptWith(Scene.Nodes.SelectMany(n=>n.MaterialIds));
        particles.ExceptWith(snapshots.Where(s=>s.TypeName!="ParticleSystemRenderer")
            .SelectMany(s=>s.Fields.Rows("m_Materials")).Select(f=>f.GetValue<string>()));
        int stale=0,previews=0,surfaces=0,fur=0,missing=0,cubemaps=0,authored=0,standardParticles=0,standard=0,mobileLit=0,mobileAdd=0;
        var materials=Scene.Materials.Values.ToArray();
        bool previewMaterial=localTest && previewShaders;
        var resolved=new System.Collections.Generic.List<(SceneMaterial Material,ObjectSnapshot Data,string Guid,string Path,V Fields,bool Packaged)>();
        int index=0;
        foreach(var material in materials)
        {
            progress?.Invoke("Materials",$"{index+1}/{materials.Length} / {material.Id}",.68f+.06f*index/materials.Length);
            index++;
            root.Snapshots.TryGetValue("AvatarMaterial."+material.Id,out var data);
            var shader=data==null ? null : root.Snapshots.GetValueOrDefault(data.Fields.TextOf("shader"));
            string guid=shader?.Fields.TextOf("guid")??"";
            string Resolve(F link)
            {
                string asset=link.Children.TextOf("guid");
                if(link.Children.IntOf("fileID")==8900000)
                {
                    if(ImportCubemap(asset) is {} cube)return cube;
                    cubemaps++;
                }
                else if(link.Children.IntOf("fileID")==2800000 && MissingProjectAsset(asset))stale++;
                else missing++;
                return "";
            }
            string materialError=null;
            var fields=data!=null ? LocalMaterialFields(data,guid,shader?.Fields.IntOf("fileID",4800000)??4800000,Resolve) :
                material.External is { Guid:BuiltinExtra, FileId:10308 } ? ShaderLabCompiler.DefaultParticleMaterial() :
                material.External!=null ? MaterialFields(material.External,clearMissing:localTest,
                    preview:previewMaterial,diagnostic:previewMaterial?WarnMissing:message=>materialError=message) : SurfaceFields(material,allowApproximation);
            if(Field(fields,"m_SavedProperties")==null)
            {
                if(!previewMaterial)
                    throw new NotSupportedException($"Unsupported avatar shader on material {material.Id}. "+
                        (materialError??"Missing project material properties."));
                WarnMissing($"Missing project material properties for {material.Id}. Using an untextured white preview.");
                fields=V.Mapping(("m_Name",V.Text(material.Id)),("m_SavedProperties",V.Mapping()));
            }
            // Materials with camera targets can retain their external .mat
            // instead of an AvatarMaterial snapshot after the build.
            if(data==null && Field(fields,"m_Shader") is {} original &&
                new ResourceReference(original) is {FileId:4800000,Guid:{} shaderGuid})
                guid=shaderGuid;
            resourceFiles.TryGetValue(guid,out var path);
            bool packaged=ShaderLabCompiler.IsLilToonShader(path);
            resolved.Add((material,data,guid,path,fields,packaged));
        }
        // The feature set must include every material before the first pass is parsed.
        if(!mobile && !localTest && resolved.Any(m=>m.Packaged))
            upload=PrepareLilToonUpload(resolved.Where(m=>m.Packaged).Select(m=>(m.Path,m.Fields)),snapshots);
        using var scope=upload;
        if(upload!=null)shaderCompiler.GeneratedShaderSource=upload.Generate;
        foreach(var (material,data,guid,path,originalFields,packaged) in resolved)
        {
            var fields=originalFields;
            bool particle=particles.Contains(material.Id);
            void ReportPreview(string kind)
            {
                var key=Guid.TryParseExact(guid,"N",out var shaderId)?shaderId.ToString("N"):"unknown";
                Console.Error.WriteLine($"{mode} shader preview {kind} GUID {key} material {material.Id}");
            }
            Scene.DetachMaterial(material);
            if(data!=null)root.RemoveSnapshot(data);
            if(mobile)
            {
                shaderCompiler.AndroidMaterial(material.Id,fields,guid,assetRoot);
                continue;
            }
            // Prefer the dedicated SDK mobile programs over generic project shaders.
            if(localTest && guid=="0b7113dea2069fc4e8943843eff19f70")
            {
                shaderCompiler.MobileStandardLite(material.Id,fields);
                mobileLit++;
            }
            else if(localTest && guid=="9200bec112b65ec4fbbbd33fa89c20f4")
            {
                shaderCompiler.MobileAdditive(material.Id,fields);
                mobileAdd++;
            }
            else if((allowApproximation || surfaceShaders) && !particle &&
                ((data==null && material.External==null && material.Smoothness.HasValue) ||
                 (Field(fields,"m_Shader") is {} standardLink && new ResourceReference(standardLink) is { Guid:BuiltinExtra, FileId:46 })))
            {
                shaderCompiler.StandardMaterial(material,fields);
                standard++;
            }
            else if((allowApproximation || surfaceShaders) && Field(fields,"m_Shader") is {} pointer &&
                new ResourceReference(pointer) is { Guid:BuiltinExtra, FileId:211 } &&
                shaderCompiler.TryStandardParticles(material.Id,fields))
                standardParticles++;
            else if((surfaceShaders || packaged) && path!=null &&
                shaderCompiler.TryAuthoredMaterial(material.Id,fields,guid,out bool geometry))
            {
                if(!packaged)authored++;
                else if(geometry)fur++;
            }
            else if(!previewShaders && (localTest || !surfaceShaders) && !(localTest && particle && material.External!=null))
                throw new NotSupportedException($"Unsupported avatar shader on material {material.Id} (GUID {guid}). Use --preview-shaders for Local Test approximations or --surface-shaders for trusted avatar exports.");
            else if(!allowApproximation)
                throw new NotSupportedException("Avatar export requires a supported shader. Unlit previews are disabled.");
            else if(particle)
            {
                ReportPreview("particle");
                shaderCompiler.PreviewParticleMaterial(material.Id,fields);
                previews++;
            }
            else
            {
                ReportPreview("surface");
                if(previewMaterial && MissingProjectAsset(guid))
                {
                    WarnMissing($"Missing project shader {guid}. Approximating Unity's InternalErrorShader with magenta.");
                    fields=ErrorMaterialFields(fields);
                }
                shaderCompiler.PreviewSurfaceMaterial(material.Id,fields);
                surfaces++;
            }
        }
        if(stale!=0)
            Console.Error.WriteLine($"{mode} resolved {stale} Texture2D slot(s) to null because their GUIDs are absent from the project.");
        if(!allowApproximation && missing+cubemaps+previews+surfaces!=0)
            throw new InvalidDataException($"Avatar export requires resolved texture slots and supported shaders ({missing} missing Texture2D, {cubemaps} unsupported cubemap).");
        if(missing+cubemaps>0)
            Console.Error.WriteLine($"{mode} used shader defaults for {missing+cubemaps} texture slot(s) ({missing} missing Texture2D, {cubemaps} unsupported cubemap).");
        if(mobileLit!=0)Console.Error.WriteLine($"{mode} mapped {mobileLit} Mobile/Standard Lite material(s) to Standard lighting.");
        if(mobileAdd!=0)Console.Error.WriteLine($"{mode} used additive blending for {mobileAdd} Mobile particle material(s).");
        if(standard!=0)Console.Error.WriteLine($"{mode} compiled Standard for {standard} material(s).");
        if(standardParticles!=0)Console.Error.WriteLine($"{mode} compiled Particles/Standard Unlit for {standardParticles} material(s).");
        if(authored!=0)Console.Error.WriteLine($"{mode} compiled authored shader effects for {authored} material(s).");
        if(previews!=0)Console.Error.WriteLine($"{mode} used an unlit particle preview for {previews} material(s). Custom shader effects are not included.");
        if(surfaces!=0)Console.Error.WriteLine($"{mode} used an unlit surface preview for {surfaces} material(s). Lighting and custom shader effects are not included.");
        if(fur!=0)Console.Error.WriteLine($"{mode} compiled geometry passes for {fur} Fur material(s).");
        if(ios!=null)
        {
            progress?.Invoke("Shaders","Compile SDK shaders for Metal",.75f);
            var repo=RepositoryDirectory(AppContext.BaseDirectory);
            var headers=NativeShaderCompiler.BuiltinShaders(repo);
            string checkout=Environment.GetEnvironmentVariable("Uni");
            if(string.IsNullOrEmpty(checkout))checkout=repo==null?null:Path.Combine(repo,"Unilacrum");
            shaderCompiler.CompileMetal(ios,assetRoot,headers,checkout);
            return File.ReadAllText(Path.Combine(headers,"license.txt"));
        }
        if(mobile)return null;
        progress?.Invoke("Shaders","Build shader programs",.74f);
        shaderCompiler.Build(invalidVariants,message=>Console.Error.WriteLine("Warning: "+message));
        if(invalidVariants is { Count: >0 })
            Console.Error.WriteLine($"{mode} omitted {invalidVariants.Count} invalid D3D11 shader jobs (E5010).");
        return licenses;
    }

    internal static string BindingName(string name) => name is "." or ".." ? "" :
        name.Replace('/','_').Replace('\\','_').Replace(':','_').Replace('\0','_');

    V SurfaceFields(SceneMaterial material,bool allowApproximation)
    {
        static V Number(float value)=>V.Text(value.ToString("R",Invariant));
        static V Pair(float x,float y)=>V.Mapping(("x",Number(x)),("y",Number(y)));
        V Slot(SceneTextureBinding texture)
        {
            // A model can retain an external image path without any decoded pixels.
            // Unity imports that slot as unassigned.
            V pointer;
            if(Scene.Textures.ContainsKey(texture.Id))
                pointer=V.Mapping(("fileID",V.Text("1")),("texture",V.Text(texture.Id)));
            else
            {
                string message=$"Missing {(texture.Embedded?"embedded":"external")} texture {texture.Id} on {material.Id} ({texture.Property}).";
                if(texture.Embedded || !allowApproximation)throw new InvalidDataException(message);
                WarnMissing(message+" Using the shader default.");
                pointer=V.Reference(0);
            }
            var uv=texture.MaterialUVTransform;
            return V.Mapping((TextureKey(texture.Property),V.Mapping(
                ("m_Texture",pointer),
                ("m_Scale",Pair(uv.M11,uv.M22)),("m_Offset",Pair(uv.M31,uv.M32)))));
        }
        var color=material.BaseColor;
        var e=material.EmissionColor??default;
        var emission=V.Mapping(("r",Number(e.X)),("g",Number(e.Y)),("b",Number(e.Z)),("a",Number(e.W)));
        var rgba=V.Mapping(("r",Number(color.X)),("g",Number(color.Y)),("b",Number(color.Z)),("a",Number(material.Opacity)));
        return V.Mapping(("m_Name",V.Text(material.Id)),("m_SavedProperties",V.Mapping(
            ("m_Colors",V.Sequence(V.Mapping(("_Color",rgba)),V.Mapping(("_EmissionColor",emission)))),
            ("m_Floats",V.Sequence(V.Mapping(("_Mode",Number(material.IsTransparent?2:0))),
                V.Mapping(("_Glossiness",Number(material.Smoothness??.5f))),V.Mapping(("_BumpScale",Number(material.NormalScale??1))))),
            ("m_TexEnvs",V.Sequence(material.Textures.Select(Slot).ToArray())))));
    }

    static V LocalMaterialFields(ObjectSnapshot material,string guid,int fileId,Func<F,string> resolve)
    {
        var fields=material.Fields;
        V Pairs(string key)=>V.Sequence(fields.Rows(key).Select(p=>
            V.Mapping((p.Children.TextOf("first"),RawValue(p["second"])))).ToArray());
        V Slot(F slot)
        {
            var id=slot.Children.TextOf("texture");
            if(id.Length==0 && slot.Children.Find("externalTexture") is {} link)id=resolve(link);
            var pointer=V.Mapping(("fileID",V.Text(id.Length==0?"0":"1")),("texture",V.Text(id)));
            return V.Mapping((slot.Children.TextOf("property"),V.Mapping(
                ("m_Texture",pointer),("m_Scale",RawValue(slot["m_Scale"])),("m_Offset",RawValue(slot["m_Offset"])))));
        }
        return V.Mapping(("m_Name",V.Text(fields.TextOf("name"))),
            ("m_Shader",V.Reference(fileId,guid,guid==BuiltinExtra?0:3)),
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
