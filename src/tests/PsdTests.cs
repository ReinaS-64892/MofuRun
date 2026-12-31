// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Prefabs;
using static Unilacrum.ComponentValue;
using static PsdFixture;

internal static class PsdTests
{
    internal static void Verify(DirectoryInfo dir,Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var importers=new PrefabImporters(new MofuRun.TexTransToolPsdImporter());
        foreach(var (packed,mask,psb,omitAlpha) in new[]{
            (false,false,false,false),(true,false,false,false),(false,true,false,false),
            (true,true,false,false),(true,true,true,false),(false,false,false,true),(true,false,false,true)})
        {
            var assets=dir.CreateSubdirectory($"Art-{packed}-{mask}-{psb}-{omitAlpha}");
            string file=Path.Combine(assets.FullName,psb?"Paint.psb":"Paint.psd");
            File.WriteAllText(file+".meta",CanvasMeta);
            var bytes=Layers(packed,mask,psb,omitAlpha:omitAlpha);
            File.WriteAllBytes(file,bytes);
            var canvas=importers.Import(file,Source).Roots.Single();
            var top=canvas.Children.First();
            long behaviour=canvas.Components.Single().FileId,transform=canvas.UnityIds().Value.Transform;
            check((psb || behaviour==Canvas && transform==Transform) &&
                canvas.Children.Count()==2 && canvas.Children.All(n=>n.Name=="Ink") &&
                top.Id!=canvas.Children.Last().Id,"TTT scripted importer identities");
            var input=TexTransTests.Avatar(64,64);
            var root=input.Roots.Single();
            ComponentValue Change(long id,string key,string value,ComponentValue pointer=null)=>Mapping(
                ("target",Reference(id,Source)),("propertyPath",Text(key)),("value",Text(value)),
                ("objectReference",pointer??Reference(0)));
            bool hidden=packed && !mask;
            input.AddNestedPrefab(33055,Source,transform,77277,root.UnityIds().Value.Transform,1,
                Change(behaviour,"TargetTexture.SelectTexture","",Reference(2800000,TexTransTests.Target,3)),
                Change(top.UnityIds().Value.GameObject,"m_IsActive",hidden?"0":"1"));
            var result=run(input,true,["--assets",assets.FullName]);
            var surface=TexTransTests.Surface(result);
            byte[] green=[0,255,0,255],blue=[0,0,255,255];
            check(surface.Rgba32[..4].SequenceEqual(hidden||mask?blue:green) &&
                surface.Rgba32[^4..].SequenceEqual(hidden?blue:green) &&
                File.ReadAllBytes(file).SequenceEqual(bytes),$"PSD pixels and source preservation, RLE={packed}, mask={mask}, PSB={psb}, RGB-only={omitAlpha}");
            if(packed && mask)
            {
                // A host can flatten the canvas into a .ulac before starting
                // MofuRun. Only subasset pointers remain to locate the source.
                var flat=TexTransTests.Avatar(64,64);
                canvas.Components.Single().SetField("TargetTexture",
                    Mapping(("SelectTexture",Reference(2800000,TexTransTests.Target,3))));
                canvas.Data.ParentId=flat.Roots.Single().Id;
                flat.Data.Nodes.Add(canvas.Scene.Data.Nodes);
                var built=run(new SceneDocument(flat.Manifest,flat.Data),true,["--assets",assets.FullName]);
                check(TexTransTests.Surface(built).Rgba32.SequenceEqual(surface.Rgba32),
                    "flattened canvas resolves imported image and mask by subasset ID");
            }
        }
    }
}
