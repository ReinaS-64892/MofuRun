// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
using lilToon;
using UnityEngine;
using UnityEngine.Rendering;
using Unilacrum;
using V=Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // All material slots, including animation swaps, have been projected by
    // WritePlayback. Read exactly the saved values passed to ShaderLabCompiler.
    internal static LilToonUpload PrepareLilToonUpload(IEnumerable<(string Path,V Fields)> inputs,
        IEnumerable<ObjectSnapshot> snapshots)
    {
        var materials=new List<Material>();
        var assignedTexture=new Texture2D(1,1);
        var shaders=new Dictionary<string,Shader>();
        foreach(var (path,fields) in inputs)
        {
            if(!shaders.TryGetValue(path,out var shader))
            {
                shader=new Shader();
                var schema=ReadShaderProperties(path,"",shader)
                    ??throw new InvalidDataException($"Cannot read lilToon properties from {path}.");
                shader.name=schema.Fields.TextOf("name");
                // Feature tests call Material.Get* even when the .mat omits a value.
                foreach(var prop in schema.Fields.Rows("m_PropInfo").Rows("m_Props"))
                {
                    var f=prop.Children;
                    int id=Shader.PropertyToID(f.TextOf("m_Name"));
                    if(f.Find("defaultValue")!=null)shader.DefaultFloats[id]=f.FloatOf("defaultValue");
                    if(f.Find("x")!=null)shader.DefaultVectors[id]=new(f.FloatOf("x"),f.FloatOf("y"),f.FloatOf("z"),f.FloatOf("w"));
                }
                shaders.Add(path,shader);
            }
            if(!lilMaterialUtils.CheckShaderIslilToon(shader) || lilShaderUtils.IsMultiShaderName(shader.name) ||
                lilShaderUtils.IsLiteShaderName(shader.name) || lilShaderUtils.IsFakeShadowShaderName(shader.name))continue;
            var material=new Material(shader);
            var saved=fields["m_SavedProperties"];
            IEnumerable<(string Name,V Value)> Values(string key)=>Items(Field(saved,key))
                .SelectMany(row=>row.Entries).Select(p=>(p.Key.Scalar,p.Value));
            foreach(var (key,value) in Values("m_Floats"))
                material.SetFloat(key,float.Parse(value.Scalar,Invariant));
            foreach(var (key,value) in Values("m_Colors"))
                material.SetColor(key,new(Number(value,"r"),Number(value,"g"),Number(value,"b"),Number(value,"a")));
            foreach(var (key,value) in Values("m_TexEnvs"))
            {
                // Feature detection needs presence, not image pixels.
                var pointer=Field(value,"m_Texture");
                material.SetTexture(key,pointer!=null && Field(pointer,"fileID")?.Scalar is {} id && id!="0"?assignedTexture:null);
                var scale=Field(value,"m_Scale");
                var offset=Field(value,"m_Offset");
                if(scale==null || offset==null)continue;
                material.SetTextureScale(key,new(Number(scale,"x",1),Number(scale,"y",1)));
                material.SetTextureOffset(key,new(Number(offset,"x"),Number(offset,"y")));
            }
            materials.Add(material);
        }
        if(materials.Count==0)return null;
        var properties=materials[0].shader;
        // lilOptimizer only needs binding names. Object-reference keyframes
        // already contributed their materials to the projected input list.
        var clip=new AnimationClip();
        foreach(var curve in snapshots.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("curves")))
        {
            string property=curve.Children.TextOf("property");
            int start=property.IndexOf("material.",StringComparison.Ordinal);
            if(start>=0)clip.SetCurve("",typeof(Renderer),property[start..],new AnimationCurve());
        }
        var settings=ScriptableObject.CreateInstance<lilToonSetting>();
        lilToonSetting.TurnOffAllShaderSetting(ref settings);
        foreach(var material in materials)lilToonSetting.SetupShaderSettingFromMaterial(material,ref settings);
        ClipFeatures(null,clip,ref settings,false);

        // Do not specialize a property saved on only some materials. The
        // remaining ones may use a different default or a different type.
        void RetainCommon<T>(Func<Material,Dictionary<int,T>> values,params ShaderPropertyType[] allowed)
        {
            var ids=values(materials[0]).Keys.ToHashSet();
            foreach(var m in materials)
            {
                ids.IntersectWith(values(m).Keys);
                ids.RemoveWhere(id=>
                {
                    string name=Shader.IDToProperty(id);
                    int index=properties.FindPropertyIndex(name);
                    int other=m.shader.FindPropertyIndex(name);
                    return index<0 || other<0 || !allowed.Contains(properties.GetPropertyType(index)) ||
                        m.shader.GetPropertyType(other)!=properties.GetPropertyType(index) ||
                        m.shader.GetPropertyFlags(other)!=properties.GetPropertyFlags(index);
                });
            }
            foreach(var m in materials)
            {
                var map=values(m);
                foreach(int id in map.Keys)
                {
                    // SerializedProperty exposes scale/offset via the texture entry.
                    if(typeof(T)==typeof(Vector4) && Shader.IDToProperty(id).EndsWith("_ST",StringComparison.Ordinal))continue;
                    if(!ids.Contains(id))map.Remove(id);
                }
            }
        }
        RetainCommon(m=>m.scalars,ShaderPropertyType.Float,ShaderPropertyType.Range,ShaderPropertyType.Int);
        RetainCommon(m=>m.vectors,ShaderPropertyType.Color,ShaderPropertyType.Vector);
        RetainCommon(m=>m.textures,ShaderPropertyType.Texture);
        return new LilToonUpload(shaders,materials.ToArray(),clip,settings);
    }

    // The upstream scene walker is editor-only. Invoke its clip scanner on
    // projected bindings, with material swaps already covered above.
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod,Name="SetupShaderSettingFromAnimationClip")]
    static extern void ClipFeatures(lilToonSetting owner,AnimationClip clip,ref lilToonSetting settings,bool swaps);

    internal sealed class LilToonUpload(Dictionary<string,Shader> shaders,Material[] materials,AnimationClip clip,
        lilToonSetting settings) : IDisposable
    {
        // The upstream unpacker stores its parser state in static fields.
        static readonly object containerLock=new();
        readonly Dictionary<string,string> generated=new(StringComparer.Ordinal);
        DirectoryInfo scratch;

        internal string Generate(string path)
        {
            if(generated.TryGetValue(path,out var cached))return cached;
            string name=Path.GetFileNameWithoutExtension(path);
            if(shaders.TryGetValue(path,out var shader))
            {
                if(!materials.Any(m=>m.shader==shader))return null;
                if(shader.DefaultFloats.GetValueOrDefault(Shader.PropertyToID("_lilToonVersion"))!=lilConstants.currentVersionValue)
                    throw new NotSupportedException($"Unsupported lilToon shader version for container {name}.");
            }
            else if(!name.StartsWith("ltspass_",StringComparison.Ordinal) ||
                !generated.Values.Any(source=>source.Contains("UsePass \"Hidden/"+name+"/",StringComparison.Ordinal)))return null;
            string container=Path.Combine(AppContext.BaseDirectory,"lilToon","BaseShaderResources",name+".lilinternal");
            if(!File.Exists(container))throw new FileNotFoundException($"Missing lilToon container for {name}.",container);
            lock(containerLock)return Unpack(path,name,container,shader);
        }

        string Unpack(string path,string name,string container,Shader shader)
        {
            scratch??=Directory.CreateTempSubdirectory("mofurun-lil-");
            try
            {
                lilDirectoryManager.BuildDirectory=scratch.FullName;
                if(generated.Count==0)lilToonSetting.SaveShaderSetting(settings);
                // Optimize property metadata here. Input specialization runs
                // against the compiler's staged includes after pass collection.
                string source=lilShaderContainer.UnpackContainer(container,null,true);
                if(!source.Contains("SubShader") || source.Contains("*LIL_SHADER_SETTING*") ||
                    (shader!=null && !source.Contains("Shader \""+shader.name+"\"")))
                    throw new InvalidDataException($"Invalid regenerated lilToon shader {name}.");
                generated.Add(path,source);
                return source;
            }
            finally { lilDirectoryManager.BuildDirectory=null; }
        }

        public void Dispose()=>scratch?.Delete(true);

        internal void OptimizeInputs(string folder)
        {
            if(generated.Count!=0)
            {
                static int FeatureCount(IEnumerable<string> sources)=>sources.SelectMany(source=>
                    Regex.Matches(source,@"(?m)^[ \t]*#define[ \t]+(LIL_FEATURE_\w+)"))
                    .Select(m=>m.Groups[1].Value).Distinct().Count();
                int before=FeatureCount(generated.Keys.Select(File.ReadAllText));
                Console.Error.WriteLine($"lilToon: regenerated {generated.Count} shader container(s), {before} -> {FeatureCount(generated.Values)} distinct feature defines.");
            }
            string input=Path.Combine(folder,"lil_common_input_base.hlsl");
            string optimized=Path.Combine(folder,"lil_common_input_opt.hlsl");
            string common=Path.Combine(folder,"lil_common_input.hlsl");
            const string include="#include \"lil_common_input_base.hlsl\"";
            string source=File.ReadAllText(common);
            if(!source.Contains(include,StringComparison.Ordinal) || !File.Exists(input))
                throw new InvalidDataException("Unsupported lilToon input layout for avatar export.");
            // The upstream reader checks that both paths exist.
            File.Copy(input,optimized,true);
            var text=((BuildPackages)EditorPackages.Current).OptimizeLilToon(input,optimized,materials[0].shader,materials,clip);
            if(text==null)
            {
                Console.Error.WriteLine("lilToon: no common saved properties to optimize.");
                return;
            }
            // GetOptimizedText returns exception text on failure.
            if(!text.Contains("#define LIL_INPUT_BASE_INCLUDED",StringComparison.Ordinal))
                throw new InvalidDataException("lilToon input optimization failed: "+text);
            // vkd3d concatenates tex##_ST without looking up the resulting
            // identifier again. Supply typed constants for those references too.
            var types=Regex.Matches(File.ReadAllText(input),@"(?m)^[ \t]*(float4|float|uint|lilBool)[ \t]+(_\w+);")
                .ToLookup(m=>m.Groups[2].Value,m=>m.Groups[1].Value);
            text=Regex.Replace(text,@"(?m)^[ \t]*#define[ \t]+(_\w+)[ \t]+([^\r\n]+)",m=>
            {
                string name=m.Groups[1].Value;
                string type=types[name].FirstOrDefault();
                return type==null?m.Value:$"static const {type} {name} = {m.Groups[2].Value};\n{m.Value}";
            });
            File.WriteAllText(optimized,text);
            File.WriteAllText(common,source.Replace(include,"""
                #if defined(LIL_FAKESHADOW) || defined(LIL_LITE) || defined(LIL_MULTI)
                    #include "lil_common_input_base.hlsl"
                #else
                    #include "lil_common_input_opt.hlsl"
                #endif
                """,StringComparison.Ordinal));
            int count=Regex.Matches(text,@"(?m)^[ \t]*#define[ \t]+_\w+[ \t]").Count;
            Console.Error.WriteLine($"lilToon: optimized {materials.Length} material(s), {count} constant definition(s).");
        }
    }
}
