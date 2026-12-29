using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Yaml;
using static MofuRun.PlaybackFields;

// Exercise actual serialized data from the pinned OSS repositories. The
// CLI always receives a ScenePackage, including for these editor fixtures.
internal static class UpstreamTests
{
    internal static readonly string Source=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../upstream"));
    internal static SceneDocument Read(string path)
    {
        using var stream=File.OpenRead(path);
        return SceneYaml.Import(UnityYamlFile.Read(stream)).Document;
    }
    static void Clap(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        const string icon="5acca5d9b1a37724880f1a1dc1bc54d3";
        var folder=Path.Combine(Source,"modular-avatar/Samples");
        var source=Read(Path.Combine(folder,"ClapSample.prefab"));
        var built=run(source,true,["--trace-and-optimize","--assets",folder]);
        var repeat=run(built,true,[]);
        static string Icon(SceneDocument scene)=>scene.Roots.Single().Snapshots.Values
            .Where(s=>s.TypeName=="VRCExpressionsMenu").SelectMany(s=>s.Fields.Rows("controls"))
            .First(c=>c.Children.TextOf("name")=="Clap")["icon"].GetValue<string>();
        foreach(var scene in new[]{built,repeat})
        {
            var root=scene.Roots.Single();
            check(Icon(scene)==$"MofuRun.MenuIcon.{icon}:2800000:3" && !scene.Textures.ContainsKey(Icon(scene)),
                "retain an unresolved menu icon without generating image data");
            check(root.Snapshots["AvatarPlayback"].Fields.TextOf("controller")=="" &&
                root.Snapshots.Values.Any(s=>s.TypeName=="AnimatorController" &&
                    s.Fields.Rows("parameters").Any(p=>p.Children.TextOf("name")=="ClapEnable")),
                "AAO parses the merged layer after removing the outfit animator");
        }
        run(repeat,false,["--project-components"]);
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var file=Path.Combine(dir.FullName,"clap.tga");
            byte[] header=[0,0,2,0,0,0,0,0,0,0,0,0,4,0,4,0,32,8];
            File.WriteAllBytes(file,[..header,..Enumerable.Repeat((byte)255,64)]);
            File.WriteAllText(file+".meta","guid: "+icon+"\n");
            var supplied=run(repeat,true,["--assets",dir.FullName,"--project-components"]);
            foreach(var resolved in new[]{supplied,run(supplied,true,["--trace-and-optimize"])})
            {
                check(resolved.Textures[Icon(resolved)].Width==4,"resolve a deferred menu icon");
                var effect=resolved.Nodes.SelectMany(n=>n.Snapshots.Values);
                var system=effect.Single(s=>s.TypeName=="ParticleSystem");
                var renderer=effect.Single(s=>s.TypeName=="ParticleSystemRenderer");
                var parent=effect.Single(s=>s.TypeName=="ParentConstraint");
                check(system.Fields.IntOf("emitterVelocityMode")==1 &&
                    system["InitialModule"]["startColor"]["maxGradient"].Children.IntOf("m_ColorSpace")==-1 &&
                    !system["LifetimeByEmitterSpeedModule"].Children.FlagOf("enabled",true) &&
                    renderer.Fields.Rows("m_TrailVertexStreams").Select(f=>f.GetValue<ulong>()).SequenceEqual(new ulong[]{0,1,3,4}) &&
                    renderer.Fields.FloatOf("m_MeshWeighting")==1,"upgrade legacy particle system and renderer");
                check(parent.Fields.FlagOf("m_Active") && parent.Fields.Rows("m_Sources").Count==2,
                    "keep legacy active flag and parent sources");
            }
        }
        finally {dir.Delete(true);}
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        Clap(run,check);
        {
            var folder=Path.Combine(Source,"AvatarOptimizer/Test~/Assets/HAOLAN-based");
            var path=Path.Combine(folder,"HaolanLike.prefab");
            var result=run(Read(path),true,["--assets",folder]);
            var body=result.Roots.Single().Find("Body");
            check(result.Meshes[body.MeshId].Vertices.Count==0 && body.Deformation.Frames.Count==113,
                "Empty mesh preserves all named shape channels");
            var avatar=result.Roots.Single().HumanoidAvatar;
            check(avatar is {Name:"HAOLANAvatar",CullUpdateTransforms:true,HasExtraRoot:true} &&
                avatar.Human.Count==49 && avatar.Skeleton.Count==177 &&
                avatar.Human.Single(b=>b.HumanName=="LeftUpperLeg").BoneName=="UpperLeg_L",
                "read humanoid description from a text Avatar subasset");
            var mask=result.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="AvatarMask");
            check(mask.Fields.Rows("body").Count==13 && mask.Fields.Rows("body").All(row=>row.GetValue<bool>()),
                "SDK all-parts mask");
            var optimized=run(Read(path),true,["--assets",folder,"--trace-and-optimize"]);
            var descriptor=optimized.Roots.Single().Components.Single(c=>c.ClassId==114 &&
                c.ScriptReference["fileID"].Scalar=="542108242");
            check(descriptor.Properties["lipSync"].Scalar=="4","AAO remaps missing viseme mesh to parameter-only mode");
            var projected=run(optimized,true,["--project-components","--trace-and-optimize"]);
            foreach(var output in new[]{projected,run(projected,true,[])})
            {
                var rig=output.Roots.Single().Snapshots["Animator.avatar"];
                var table=rig["m_Avatar"];
                check(rig["m_AvatarSize"].GetValue<ulong>()==29164 &&
                    table["m_AvatarSkeleton"]["data"]["m_ID"].Children[1].GetValue<ulong>()==0x7d6c8db2 &&
                    table["m_HumanSkeletonReverseIndexArray"].Children[0].GetValue<long>()==-1 &&
                    table["m_DefaultPose"]["data"]["m_X"].Children.Count==175 &&
                    rig["m_TOS"].Children.Any(p=>p.Children.TextOf("second")=="Armature/Hips") &&
                    rig["m_HumanDescription"]["m_Human"].Children.Count==49,"retain stripped rig after AAO");
                PlaybackTests.Bundle(output);
            }
        }
        foreach(bool staged in new[]{false,true})
        {
            var folder=Path.Combine(Source,"AvatarOptimizer/Test~/Basic/RemoveUnusedMaterialProperties");
            var root=PlaybackTests.Fixture();
            const string source="a622cee6f472e477b937287c42817af5";
            root.Scene.AddExternalMaterial("cloth",source,2100000);
            PlaybackTests.Skin(root,"Clothes","Shape").MaterialId="cloth";
            var input=root.Scene;
            if(staged)
            {
                input=run(input,true,["--assets",folder]);
                check(input.Textures.Count==5,"No material cleanup without Trace and Optimize");
            }
            var result=run(input,true,staged?["--trace-and-optimize"]:["--trace-and-optimize","--assets",folder]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)result=run(result,true,[]);
                var material=result.Roots.Single().Snapshots["AvatarMaterial.cloth"].Fields;
                var slots=material.Rows("textureSlots");
                check(result.Materials["cloth"].External?.Guid==source && result.Textures.Count==2 &&
                    slots.Select(v=>v.Children.TextOf("property")).SequenceEqual(["_MainTex","_MainTex2nd"]) &&
                    slots.All(v=>result.Textures.ContainsKey(v.Children.TextOf("texture"))) &&
                    material.Rows("m_Colors").Select(v=>v.Children.TextOf("first")).SequenceEqual(["_Color","_Color2nd"]),
                    $"T&O source shader staged={staged} pass={pass} textures={result.Textures.Count} slots={slots.Count}");
            }
        }
        foreach(var mode in new[]{"none","enabled","keep shapes"})
        {
            var folder=Path.Combine(Source,"AvatarOptimizer/Test~/AnimatorParser");
            var input=Read(Path.Combine(folder,"AnimatorParserAnimated.prefab"));
            var root=input.Roots.Single();
            var animator=root.Components.Single(c=>c.ClassId==95);
            animator.SetField("m_Controller",ComponentValue.Reference(9100000,"635a5897bbd744e71a76ca8c005ebeab",2));
            if(mode!="none")root.AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15",
                ("optimizeBlendShape",ComponentValue.Text(mode=="enabled"?"1":"0")));
            var result=run(input,true,["--assets",folder,"--project-components"]);
            var avatar=result.Roots.Single();
            var mesh=result.Meshes[avatar.MeshId];
            var names=avatar.Deformation.Frames.Select(f=>f.Name);
            // Upstream AnimatorTest.TestParseWhole identifies seven always-100
            // channels and two always-10 channels. The rest are variable,
            // partially applied, absent or have zero layer weight.
            if(mode=="enabled")check(names.SequenceEqual(new[]{2,3,5,6,11,15}.Select(i=>"shape"+i)) &&
                mesh.Vertices.All(v=>Math.Abs(v.Z-7.2f)<1e-5), "AAO controller-dependent shape freezing");
            else check(names.SequenceEqual(Enumerable.Range(0,20).Select(i=>"shape"+i)) &&
                mesh.Vertices.Count==3 && mesh.Triangles.SequenceEqual(new[]{0,1,2,2,1,0}) &&
                avatar.Deformation.Frames.All(f=>f.DeltaVertices.All(v=>v==System.Numerics.Vector3.UnitZ)),
                "AAO upstream YAML mesh geometry");
            PlaybackTests.Bundle(run(result,true,[]));
        }
        var fixtures=Path.Combine(Source,"modular-avatar/UnitTests~/VRChatTests");
        foreach(bool trace in new[]{true,false})
        {
            var folder=Path.Combine(fixtures,"MergeAnimatorTests/ProxyAnim");
            var input=Read(Path.Combine(folder,"ProxyAnimTest.prefab"));
            var result=run(input,true,trace?["--assets",folder,"--trace-and-optimize"]:["--assets",folder]);
            const string proxy="645a7092829eff9478fb3a29f959a6fa";
            for(int pass=0;pass<2;pass++)
            {
                if(pass!=0)result=run(result,true,[]);
                var assets=result.Roots.Single().Snapshots;
                var key="AvatarClip."+proxy+":7400000";
                var clip=assets[key];
                check(clip.Fields.TextOf("name")=="proxy_tpose" && clip.Fields.TextOf("sdkProxy")==proxy &&
                    clip.Fields.Rows("curves").Count==0 && assets.Values.Where(s=>s.TypeName=="AnimatorController")
                        .SelectMany(s=>s.Fields.Rows("clips")).Any(f=>f.GetValue<string>()==key),
                    "SDK proxy identity in merged FX layer");
            }
        }
        var rename=Path.Combine(fixtures,"RenameParametersTests");
        {
            var settings=Read(Path.Combine(Source,"modular-avatar/UnitTests~/GenericTests/MeshSettingsTests/MeshSettingsTests.prefab"));
            var output=run(settings,true,[]);
            var target=output.Nodes.Single(n=>n.Name=="ProbeTarget").TransformReference["fileID"].Scalar;
            foreach(string name in new[]{"SkinnedMeshRenderer","MeshRenderer","TrailRenderer","ParticleSystemRenderer","SetOrInherit"})
            {
                var obj=output.Nodes.Single(n=>n.Name==name && n.Parent?.Name=="ProbeTargetRenderers");
                var renderer=obj.Components.Single(c=>c.ClassId is 23 or 96 or 137 or 199);
                check(renderer.Properties["m_ProbeAnchor"]["fileID"].Scalar==target,"MA probe anchor for "+name);
            }
            var inherit=output.Nodes.Single(n=>n.Name=="Inherit" && n.Parent?.Name=="Bounds")
                .Components.Single(c=>c.ClassId==137).Properties;
            check(inherit["m_RootBone"]["fileID"].Scalar==target && inherit["m_AABB"]["m_Center"]["z"].Scalar=="3"
                && inherit["m_AABB"]["m_Extent"]["x"].Scalar=="4","MA inherited raw bounds");
        }
        {
            var input=Read(Path.Combine(fixtures,"WorldFixedObjectTest/Simple.prefab"));
            var output=run(input,true,[]);
            check(output.Nodes.Any(n=>n.Snapshots.Values.Any(s=>s.TypeName=="ParentConstraint")),"MA Simple World Fixed Object fixture");
        }
        SceneNode Build(string file,bool trace=false)
        {
            var input=Read(Path.Combine(fixtures,"Animation",file+".prefab"));
            if(trace)input.Roots.Single().AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15");
            return run(input,true,["--assets",fixtures]).Roots.Single();
        }
        {
            var audio=Build("PlayAudio/PlayAudioRemapping").Snapshots.Values.Where(s=>s.TypeName=="VRCAnimatorPlayAudio").ToArray();
            check(audio.Length>=2 && audio.All(item=>item.Fields.TextOf("SourcePath")=="New Parent/Bone Proxy/Audio Source"),
                "MA upstream Play Audio remapping");
        }
        {
            var root=Build("AnimParameterPathRewrite/AnimParameterPathRewriting");
            var names=root.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip")
                .SelectMany(s=>s.Fields.Rows("curves"))
                .Where(c=>c["target"].Children.IntOf("class")==95 && c.Children.TextOf("path")=="")
                .Select(c=>c.Children.TextOf("property")).ToArray();
            check(names.Count(s=>s=="x")==2 && !names.Contains("p"),"MA upstream animator override motion paths: "+string.Join(",",names));
        }
        {
            var root=Build("ConvertConstraint/WhenReplacedObjectIsConverted_AnimationIsAdjusted");
            check(root.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("curves"))
                .Any(c=>c["target"].Children.TextOf("script").EndsWith(".VRCAimConstraint")),"MA upstream converted constraint binding");
        }
        {
            var root=Build("MMD/MMDMode_OptInFirstLayer");
            var names=root.Snapshots.Values.Where(s=>s.TypeName=="AnimatorController")
                .SelectMany(s=>s.Fields.Rows("layers")).Select(l=>l.Children.TextOf("name")).ToArray();
            check(names.Count(n=>n=="Modular Avatar: MMD Dummy")==2 && names.Contains("Modular Avatar: MMD Control")
                && new[]{"OptIn","L0","L1","L2"}.All(names.Contains) &&
                !root.Snapshots.Values.Any(s=>s.TypeName=="ModularAvatarMMDLayerControl"),"MA MMD layer controls");
            var edges=root.Snapshots.Values.Where(s=>s.TypeName=="AnimatorController").SelectMany(s=>s.Fields.Rows("layers"))
                .Single(l=>l.Children.TextOf("name")=="Modular Avatar: MMD Control").Children.Rows("states")
                .SelectMany(s=>s.Children.Rows("transitions")).Select(e=>e.Children).ToArray();
            check(edges.Length==3 && edges.All(e=>e.FlagOf("hasExitTime") && !e.FlagOf("fixedDuration") &&
                    e.FloatOf("duration")==.1f && e.FloatOf("exitTime")==.9f),
                "MA virtual transitions retain Unity constructor defaults");
        }
        foreach(var test in new[]{"FixupExpressionsMenuPassTests/OddSizedTextureTest","ExpressionMenuFixupTests/ExpressionsMenuFixupTestAvatar"})
        {
            var input=Read(Path.Combine(fixtures,test+".prefab"));
            input.Roots.Single().AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15");
            var output=run(input,true,["--assets",fixtures]);
            int count=output.Textures.Count;
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)output=run(output,true,[]);
                var icons=output.Roots.Single().Snapshots.Values.Where(s=>s.TypeName=="VRCExpressionsMenu")
                    .SelectMany(s=>s.Fields.Rows("controls")).Select(c=>c.Children.TextOf("icon"))
                    .Where(i=>i.Length!=0).Select(i=>output.Textures[i]).ToArray();
                check(icons.Length>0 && output.Textures.Count==count,"MA menu icon references and reuse");
                if(test.Contains("OddSized"))check(icons[0].Width==124 && icons[0].Height==48,"MA odd-sized icon");
                else check(icons[0].Width==192 && icons[0].Height==256 && icons[1].Width==256 && icons[1].Height==192,
                    "MA large menu icons preserve aspect ratio");
                check(output.Textures.Values.All(t=>t.Width<=256 && t.Height<=256 && t.Rgba32.ToArray().Any(b=>b>0)),"MA image pixels and dead originals");
            }
        }
        foreach(var name in new[]{"BaseController","MergedController","MergedController_AC2"})
        foreach(bool trace in new[]{false,true})
        {
            var input=Read(Path.Combine(fixtures,"SyncedLayerHandling",name+".prefab"));
            if(trace)input.Roots.Single().AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15");
            var result=run(input,true,["--assets",fixtures]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)result=run(result,true,[]);
                var assets=result.Roots.Single().Snapshots;
                var controller=assets.Values.Single(s=>s.TypeName=="AnimatorController" &&
                    s.Fields.Rows("layers").Any(l=>l.Children.TextOf("name")=="sync"));
                var layers=controller.Fields.Rows("layers");
                var scene=new MofuRun.SceneBinding(result);
                var restored=(UnityEditor.Animations.AnimatorController)scene.SnapshotTarget(controller.Key,
                    typeof(UnityEditor.Animations.AnimatorController));
                var names=restored.animationClips.Select(c=>c.name).ToHashSet();
                var sync=layers.Single(l=>l.Children.TextOf("name")=="sync");
                int index=sync.Children.IntOf("syncedLayerIndex",-1);
                check(index>=0 && layers[index].Children.TextOf("name")=="main","MA synchronized layer index");
                var main=layers[index];
                foreach(int i in new[]{1,2})
                {
                    SnapshotField State(SnapshotField layer)=>layer.Children.Rows("states").Single(s=>s.Children.TextOf("name")=="m"+i);
                    string Clip(SnapshotField layer)=>assets[State(layer).Children.Rows("motions").Single().Children.TextOf("clip")].Fields.TextOf("name");
                    check(Clip(main).Contains("m"+i) && Clip(sync).Contains("m"+(i+2)) &&
                        State(sync).Children.FlagOf("motionOverride"),"MA synchronized motion overrides");
                    check(names.Contains(Clip(sync)) && names.Contains(Clip(main)),"synchronized clips included in controller dependencies");
                }
                var state=sync.Children.Rows("states").Single(s=>s.Children.FlagOf("behaviourOverride"));
                var driver=assets[state.Children.Rows("behaviours").Single().GetValue<string>()];
                int expected=name=="MergedController_AC2"?index:1;
                check(driver.TypeName=="VRCAnimatorLayerControl" && driver.Fields.IntOf("layer")==expected,
                    $"MA synchronized behaviour {name} expected layer {expected}, got {driver.Fields.IntOf("layer")}");
            }
        }
        foreach(var test in new[]{"RenamesTransitionParameters","RaycastAndPhysBone/RaycastAndPhysBone"})
        {
            var input=Read(Path.Combine(rename,test+".prefab"));
            var output=run(input,true,["--assets",rename]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)output=run(output,true,[]);
                var root=output.Roots.Single();
                var conditions=root.Snapshots.Values.Where(s=>s.TypeName=="AnimatorController")
                    .SelectMany(c=>c.Fields.Rows("layers")).SelectMany(l=>l.Children.Rows("states"))
                    .SelectMany(state=>state.Children.Rows("transitions")).SelectMany(t=>t.Children.Rows("conditions"))
                    .Select(c=>c.Children.TextOf("parameter")).ToHashSet();
                if(test.StartsWith("Renames"))
                    check(conditions.Contains("y") && !conditions.Contains("x"),"MA upstream transition parameter remap");
                else
                {
                    check(new[]{"rc2_Hit","rc2_Ratio","rc2_Distance","pb2_IsGrabbed","pb2_Angle","pb2_Stretch","pb2_Squish"}
                        .All(conditions.Contains) && !conditions.Contains("pb2_Unmapped") && !conditions.Contains("rc2_Unmapped"),
                        "MA upstream raycast and PhysBone transitions: "+string.Join(",",conditions));
                    var names=output.Nodes.SelectMany(n=>n.Components).SelectMany(c=>c.Properties.Values("parameter"))
                        .Select(v=>v.Scalar).ToHashSet();
                    check(names.Contains("rc2") && names.Contains("pb2"),"SDK parameter writeback");
                }
            }
        }
    }
}
