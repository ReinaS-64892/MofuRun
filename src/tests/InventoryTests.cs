// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using MofuRun;
using Unilacrum;
using Unilacrum.Yaml;
using static Unilacrum.ComponentValue;

internal static class InventoryTests
{
    internal static void Verify(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            string Save(string name,SceneDocument scene)
            {
                var asset=SceneYaml.Export(scene,name).First();
                string file=Path.Combine(assets.FullName,name);
                File.WriteAllText(file,asset.Content.Source);
                File.WriteAllText(file+".meta",asset.Metadata.Source);
                return asset.Guid;
            }
            void Descriptor(SceneNode n)=>n.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
            SceneComponent Pipeline(SceneNode n)=>n.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861);
            var root=new SceneDocument().CreateGameObject("Secret");
            Descriptor(root);
            var pipeline=Pipeline(root);
            string guid=Save("base.prefab",root.Scene);
            var variant=new SceneDocument();
            var instance=variant.AddPrefabInstance(12345,guid);
            Save("variant.prefab",variant);
            var modification=instance.Modification;
            modification.SetEntry("m_RemovedComponents",modification["m_RemovedComponents"],
                Sequence(Reference(pipeline.FileId,guid)));
            Save("removed.prefab",variant);
            var scene=new SceneDocument();
            var parent=scene.CreateGameObject("Container");
            Descriptor(parent);
            Pipeline(parent.CreateChild("Separate"));
            var nested=parent.CreateChild("Duplicate");
            nested.Active=false;
            Descriptor(nested);
            Pipeline(nested);
            nested.CreateChild("Keep");
            var other=scene.CreateGameObject("Duplicate");
            Descriptor(other);
            Pipeline(other);
            scene.AddSetting(SceneSettingKind.RenderSettings,77,Mapping(("m_Fog",Text("1"))));
            Save("avatars.unity",scene);
            var broken=new SceneDocument();
            broken.AddPrefabInstance(45678,"abcdefabcdefabcdefabcdefabcdefab");
            Save("broken.prefab",broken);
            var items=LocalTestInventory.Scan(project.FullName).ToDictionary(i=>Path.GetFileName(i.Path));
            check(items.Count==5 && items["base.prefab"].Avatars.Length==1 &&
                items["variant.prefab"].Avatars.Length==1 && items["removed.prefab"] is {Error:null,Avatars.Length:0}
                && items["broken.prefab"].Error!=null,"Scan inherited and removed components, report missing dependencies");
            var sdk=project.CreateSubdirectory("Packages/com.vrchat.avatars/Samples");
            foreach(string ext in new[]{".prefab",".prefab.meta"})
                File.Move(Path.Combine(assets.FullName,"base"+ext),Path.Combine(sdk.FullName,"base"+ext));
            var filtered=LocalTestInventory.Scan(project.FullName).ToDictionary(i=>Path.GetFileName(i.Path));
            check(!filtered.ContainsKey("base.prefab") && filtered["variant.prefab"].Avatars.Length==1,
                "Exclude SDK entries but resolve user variants of SDK prefabs");
            check(LocalTestInventory.Scan(project.FullName,includeSdkAvatars:true)
                .Single(i=>Path.GetFileName(i.Path)=="base.prefab").Avatars.Length==1,"Opt into SDK avatars");
            // Each file warms its parent for the next one. Reuse cannot bypass
            // the expansion depth check or mutate a sibling's inherited components.
            var chain=guid;
            for(int depth=1;depth<=129;depth++)
            {
                var layer=new SceneDocument();
                layer.AddPrefabInstance(100000+depth,chain);
                chain=Save($"layer{depth:D3}.prefab",layer);
            }
            var ordered=LocalTestInventory.Scan(project.FullName).ToArray();
            check(ordered.Select(i=>i.Path).SequenceEqual(ordered.Select(i=>i.Path).Order(StringComparer.Ordinal)) &&
                ordered.Single(i=>i.Path.EndsWith("layer128.prefab")).Avatars.Length==1 &&
                ordered.Single(i=>i.Path.EndsWith("layer129.prefab")).Error?.Contains("excessively deep")==true &&
                ordered.Single(i=>i.Path.EndsWith("variant.prefab")).Avatars.Length==1,
                "Ordered inventory, depth limit and recovery after cached expansion failures");
            var avatars=items["avatars.unity"].Avatars;
            check(avatars.Length==2 && avatars.Select(a=>a.Id).Distinct().Count()==2,
                "Include inactive and same-name avatars, require both components on one node");
            var selected=SceneBinding.SelectAvatar(scene,nested.Id);
            check(selected.Settings.Count==0 && selected.Nodes.Count==2 && selected.Roots.Single().Find("Keep")!=null,"Isolate a nested scene avatar");
            root.Scene.AddSetting(SceneSettingKind.NavMeshSettings,78,Mapping());
            var single=SceneBinding.SelectAvatar(root.Scene,root.Id);
            check(single.Settings.Count==0 && single.Roots.Single().Id==root.Id,
                "Exclude scene settings even when the avatar is the only root");
        }
        finally { project.Delete(true); }
    }
}
