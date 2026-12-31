// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Unilacrum;
using Unilacrum.Prefabs;
using static Unilacrum.ComponentValue;

// Opt-in compatibility probe for trusted shader checkouts. No Unity scripts,
// authored materials or external textures are required for the baseline.
internal static class ShaderSurvey
{
    internal static void Run(string directory)
    {
        var options=new EnumerationOptions { RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,
            IgnoreInaccessible=false,MatchCasing=MatchCasing.CaseInsensitive };
        var files=Directory.EnumerateFiles(directory,"*.shader",options).Order(StringComparer.Ordinal);
        foreach(string file in files)
        {
            string relative=Path.GetRelativePath(directory,file);
            Console.Error.WriteLine($"Shader survey {JsonSerializer.Serialize(relative)}");
            var timer=Stopwatch.StartNew();
            string status="unsupported",reason=null;
            int variants=0;
            try
            {
                var scene=new SceneDocument();
                scene.CreateGameObject("Probe");
                string parent=Path.GetDirectoryName(file);
                string package=File.Exists(Path.Combine(parent,"Includes","lil_pipeline_brp.hlsl")) &&
                    File.Exists(Path.Combine(parent,"..","LICENSE")) ? parent : "";
                var importer=new ShaderLabCompiler(scene,package,_=>file,_=>throw new InvalidDataException("Unexpected texture."),(folder,count)=>
                {
                    variants=count;
                    MofuRun.NativeShaderCompiler.Compile(folder,count);
                });
                var mat=Mapping(("m_Name",Text("Probe")),("m_SavedProperties",Mapping()));
                if(importer.TryAuthoredMaterial("probe",mat,new string('1',32),message=>reason=message))
                {
                    importer.Build();
                    status="compiled";
                }
            }
            catch(Exception e) when(e is not OutOfMemoryException)
            {
                status="failed";
                reason=e.Message;
            }
            Console.WriteLine(JsonSerializer.Serialize(new {file=relative,
                status,reason,variants,ms=timer.ElapsedMilliseconds}));
        }
    }
}
