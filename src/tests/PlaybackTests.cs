using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Unilacrum;
using Unilacrum.AssetBundle;
using static Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;
using Descriptor=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using static MofuRun.PlaybackFields;

static class PlaybackTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Settings="89c938d7d8a741df99f2eda501b3a6fe";
    const string Installer="7ef83cb0c23d4d7c9d41021e544a1978";
    const string Item="3b29d45007c5493d926d2cd45a489529";
    const string Parameters="71a96d4ea0c344f39e277d82035bf9bd";
    const string Toggle="a162bb8ec7e24a5abcf457887f1df3fa";

    internal static void Bundle(SceneDocument scene)
    {
        using var output=new MemoryStream();
        PrefabBundleWriter.Write(output,scene,"playback.prefab.unity3d",BundleTarget.StandaloneWindows64,
            BundleCompression.None,new AvatarProfile(new("VRCSDK3A.dll","VRC.SDK3.Avatars.Components","VRCAvatarDescriptor"),
                new("VRCCore-Editor.dll","VRC.Core","PipelineManager"),Vector3.Zero));
        if(output.Length==0) throw new Exception("Expected Unilacrum prefab bundle");
    }
    internal static SceneNode Fixture()
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        scene.AddMaterial("mat",Vector3.One);
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        root.AddMonoBehaviour(Settings,("m_mmdWorldSupport",Text("0")));
        return root;
    }
    static void VerifyClipCache(Action<bool,string> check)
    {
        const string guid="abababababababababababababababab";
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string file=Path.Combine(temp.FullName,"Binding.anim");
            File.WriteAllText(file,"""
                --- !u!74 &7400000
                AnimationClip:
                  m_Name: Binding
                  m_SampleRate: 30
                  m_WrapMode: 0
                  m_Bounds:
                    m_Center: {x: 0, y: 0, z: 0}
                    m_Extent: {x: 1, y: 1, z: 1}
                  m_AnimationClipSettings:
                    m_StartTime: 0
                    m_StopTime: 1
                  m_FloatCurves:
                  - classID: 114
                    script: {fileID: 11500000, guid: 11111111111111111111111111111111, type: 3}
                    attribute: amount
                    path: Face
                    curve:
                      m_Curve:
                      - {time: 0, value: 10}
                  m_ClipBindingConstant:
                    genericBindings:
                    - {path: 0, typeID: 137, attribute: 1, customType: 21}
                  m_PPtrCurves:
                  - classID: 137
                    attribute: m_Materials.Array.data[0]
                    path: ""
                    curve:
                    - {time: 0, value: {fileID: 21}}
                    - {time: 1, value: {fileID: 0}}
                  - classID: 137
                    attribute: m_Materials.Array.data[1]
                    path: ""
                    curve:
                    - {time: 0, value: {fileID: 22}}
                """);
            void Load(string prefix,Type script)
            {
                var calls=new System.Collections.Generic.List<string>();
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,id=>files[id],_=>"",pointer=>
                {
                    calls.Add(pointer["fileID"].Scalar);
                    return prefix+calls.Last();
                }) {ResolveScript=(_,_)=>script};
                var clip=loader.ImportBuildAssets([Reference(7400000,guid,2)]).Single();
                var keys=clip["materialCurves"].Children.SelectMany(track=>track["frames"].Children)
                    .Select(frame=>frame["material"].GetValue<string>());
                check(calls.SequenceEqual(new[]{"21","22"}) && keys.SequenceEqual(new[]{prefix+"22",prefix+"21",""}) &&
                    clip["curves"].Children.Single()["target"]["script"].GetValue<string>()==script.FullName &&
                    !clip.Fields.Any(f=>f.Name=="cacheBindings"),"Rebind cached materials and invalidate changed scripts");
            }
            Load("first",typeof(UnityEngine.Transform));
            Load("second",typeof(UnityEngine.Transform));
            Load("third",typeof(UnityEngine.Animator));

            const string pose="cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd";
            string poseFile=Path.Combine(temp.FullName,"Pose.anim");
            string plain=File.ReadAllText(file).Split("  m_PPtrCurves:")[0]
                .Replace("classID: 114","classID: 137").Replace("attribute: amount","attribute: blendShape.Smile");
            {
                // The two keys at one second form a jump, not redundant data.
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
                File.WriteAllText(file,plain.Replace("m_StopTime: 1","m_StopTime: 3")
                    .Replace("      - {time: 0, value: 10}", """
                              - {time: 0, value: 1}
                              - {time: 1, value: 3}
                              - {time: 1, value: 7}
                              - {time: 3, value: 9}
                        """));
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,_=>file,_=>"",_=>"");
                var clip=loader.ImportBuildAssets([Reference(7400000,guid,2)]).Single();
                var keys=AnimationSampling.Keys(clip["curves"].Children.Single()["keys"]);
                check(keys.Select(k=>k.Time).SequenceEqual([0f,1f,1f,3f]) &&
                    keys.Select(k=>k.Value).SequenceEqual([1f,3f,7f,9f]),"Keep coincident .anim keys in source order");
                using var writer=new BinaryWriter(Stream.Null);
                AnimationWriter.Clip(writer,clip,_=>0,new System.Collections.Generic.Dictionary<string,long>());
            }
            {
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
                File.WriteAllText(file,plain.Replace("value: 10","value: 10, inSlope: .nan, outSlope: .inf, inWeight: .inf"));
                var messages=new System.Collections.Generic.List<string>();
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,_=>file,_=>"",_=>""){WarnInvalidTangent=messages.Add};
                var clip=loader.ImportBuildAssets([Reference(7400000,guid,2)]).Single();
                var sample=clip["curves"].Children.Single()["keys"].GetValue<ReadOnlyMemory<byte>>().Span;
                check(messages.Count==1 && BitConverter.ToSingle(sample[8..])==0 && float.IsInfinity(BitConverter.ToSingle(sample[12..])),
                    "Preview repairs invalid tangents and preserves stepped slopes");
                try
                {
                    new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,_=>file,_=>"",_=>"").ImportBuildAssets([Reference(7400000,guid,2)]).ToArray();
                    throw new Exception("Strict import reused preview tangent values");
                }
                catch(InvalidDataException e) when(e.Message.Contains("Invalid Animator key")) {}
            }
            File.WriteAllText(file,plain.Replace("m_StopTime: 1","m_StopTime: 1\n    m_HasAdditiveReferencePose: 1"+
                "\n    m_AdditiveReferencePoseTime: 0\n    m_AdditiveReferencePoseClip: {fileID: 7400000, guid: "+pose+", type: 2}"));
            void Pose(int sample,bool poseFirst)
            {
                File.WriteAllText(poseFile,plain.Replace("value: 10","value: "+sample));
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file},{pose,poseFile}};
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,id=>files[id],_=>"",_=>"");
                var roots=new[]{Reference(7400000,pose,2),Reference(7400000,guid,2)};
                var clips=loader.ImportBuildAssets(roots.Skip(poseFirst?0:1)).ToDictionary(c=>c.Key);
                var owner=clips.Values.Single(c=>c.Fields.Any(f=>f.Name=="additiveReferencePoseClip"));
                var dependency=owner["additiveReferencePoseClip"].GetValue<string>();
                check(clips.Count==2 && clips.ContainsKey(dependency) && dependency!=owner.Key &&
                    owner["curves"].Children.Single()["reference"].GetValue<float>()==sample,
                    "Rebind additive pose IDs and resample on dependency changes");
            }
            Pose(7,false);
            Pose(7,true);
            Pose(7,false);
            Pose(9,false);
            File.Delete(poseFile);
            {
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
                int warnings=0;
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,id=>files[id],_=>"",_=>"")
                {
                    MissingPoseAsset=ptr=>{warnings++;return ptr["guid"].Scalar==pose;}
                };
                var clip=loader.ImportBuildAssets([Reference(7400000,guid,2)]).Single();
                var curve=clip["curves"].Children.Single();
                check(warnings==1 && !clip.Fields.Any(f=>f.Name=="additiveReferencePoseClip") &&
                    !curve.Children.Any(f=>f.Name=="reference") &&
                    BitConverter.ToSingle(curve["keys"].GetValue<ReadOnlyMemory<byte>>().Span[4..])==10,
                    "A deleted additive pose leaves the original keys and no stale sampled values");
                try
                {
                    new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,id=>files[id],_=>"",_=>"")
                        .ImportBuildAssets([Reference(7400000,guid,2)]).ToArray();
                    throw new Exception("Strict import reused a clip with a missing pose");
                }
                catch(System.Collections.Generic.KeyNotFoundException) {}
            }
            Pose(11,false);
            foreach(var (type,property,custom) in new[]{
                (23,"material._Color.g",22),(108,"m_Intensity",25),(198,"EmissionModule.enabled",27)})
            {
                File.WriteAllText(file,plain.Replace("classID: 137","classID: "+type)
                    .Replace("blendShape.Smile",property));
                var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,_=>file,_=>"",_=>"");
                var clip=loader.ImportBuildAssets([Reference(7400000,guid,2)]).Single();
                check(clip["curves"].Children.Single()["target"].Children.IntOf("custom")==custom,
                    "editor clip import keeps player binding for "+property);
            }
        }
        finally { temp.Delete(true); }
    }

    static void VerifyMissingBehaviour(Action<bool,string> check)
    {
        const string guid="abababababababababababababababab", script="cccccccccccccccccccccccccccccccc";
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string file=Path.Combine(temp.FullName,"Behaviour.controller");
            File.WriteAllText(file,$$"""
                --- !u!91 &9100000
                AnimatorController:
                  m_Name: Example
                  m_AnimatorLayers:
                  - m_Name: Base
                    m_StateMachine: {fileID: 2}
                  - m_Name: Synced
                    m_SyncedLayerIndex: 0
                    m_Behaviours:
                    - m_State: {fileID: 3}
                      m_StateMachineBehaviours: [{fileID: 4}]
                --- !u!1107 &2
                AnimatorStateMachine:
                  m_DefaultState: {fileID: 3}
                  m_ChildStates:
                  - m_State: {fileID: 3}
                  m_StateMachineTransitions: {}
                --- !u!1102 &3
                AnimatorState:
                  m_Name: Wait
                  m_Motion: {fileID: 0}
                  m_StateMachineBehaviours: [{fileID: 4}, {fileID: 5}]
                --- !u!114 &4
                MonoBehaviour:
                  m_Script: {fileID: 11500000, guid: {{script}}, type: 3}
                --- !u!114 &5
                MonoBehaviour:
                  m_Script: {fileID: 11500000, guid: d1d979d3cedd4ddd969f414e2ea04fb8, type: 3}
                """);
            var files=new System.Collections.Generic.Dictionary<string,string>{{guid,file}};
            var warnings=new System.Collections.Generic.List<string>();
            ObjectSnapshot[] Import(bool preview)
            {
                var loader=new Unilacrum.Prefabs.AvatarPlayback(temp.FullName,files,id=>files[id],_=>"",_=>"")
                {
                    WarnMissingBehaviour=preview?warnings.Add:null
                };
                return loader.ImportBuildAssets([Reference(9100000,guid,2)]).ToArray();
            }
            void VerifyScript(string reason)
            {
                try { Import(false);check(false,"Strict import rejects unknown behaviours"); }
                catch(InvalidDataException e) when(e.Message.Contains(reason) && e.Message.Contains("fileID 11500000")) {}
                warnings.Clear();
                var assets=Import(true);
                var layers=assets.Single(s=>s.TypeName=="AnimatorController")["layers"].Children;
                var remaining=layers[0]["states"].Children.Single()["behaviours"].Children.Single();
                check(warnings.Count==2 && warnings.All(w=>w.Contains(reason) && w.Contains(script+":11500000")) &&
                    layers[1]["states"].Children.Single()["behaviours"].Children.Count==0 &&
                    remaining.GetValue<string>()==assets.Single(s=>s.TypeName=="ModularAvatarMMDLayerControl").Key,
                    "Local Test omits only unknown behaviours on regular and synchronized layers");
            }
            VerifyScript("outside the asset index");
            files.Add(script,Path.Combine(temp.FullName,"Unknown.cs"));
            VerifyScript("unrecognized script");

            // A known SDK asset used in the wrong slot must still fail.
            files[script]=Path.Combine(temp.FullName,"VRCSDK3A.dll");
            File.WriteAllText(file,File.ReadAllText(file).Replace("11500000, guid: "+script,"-340790334, guid: "+script));
            try { Import(true);check(false,"Known script type mismatch must fail"); }
            catch(InvalidDataException e) when(e.Message.Contains("fileID -340790334")) {}
        }
        finally { temp.Delete(true); }
    }

    // A viseme list precedes the layer array in this descriptor. Shrinking it
    // by one used to break projection, by five it broke RawLinks on write.
    static void VerifyLayerResize(int before,int after,Action<bool,string> check)
    {
        const string guid="aaaabbbbccccddddeeeeffff00001111";
        var root=new SceneDocument().CreateGameObject("Avatar");
        root.AddSnapshot(Clip("Face"));
        root.AddSnapshot(Controller());
        var source=root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
            ("VisemeBlendShapes",Sequence(Enumerable.Repeat(Text("Old"),before).ToArray())),
            ("customizeAnimationLayers",Text("1")),("baseAnimationLayers",Sequence(
                Mapping(("type",Text("0")),("isDefault",Text("0")),("animatorController",Reference(9100000,guid,2))),
                Mapping(("type",Text("5")),("isDefault",Text("0")),("animatorController",Mapping(("$snapshot",Text("AvatarController.1"))))))));
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            temp.CreateSubdirectory("Assets");
            var binding=new MofuRun.SceneBinding(root.Scene,temp.FullName,project:true,tolerateMissing:true);
            binding.Enter();
            try
            {
                binding.Root.GetComponent<Descriptor>().VisemeBlendShapes=Enumerable.Repeat("New",after).ToArray();
                binding.FlushSdkFields();
                binding.WritePlayback();
                var written=source.Properties["baseAnimationLayers"].Items.First();
                check(source.Properties["VisemeBlendShapes"].Items.Count()==after &&
                    written["type"].Scalar=="0" && written["animatorController"]["guid"].Scalar==guid &&
                    written["animatorController"]["fileID"].Scalar=="9100000",
                    "External controller survives descriptor resize");
                binding.ProjectComponents(true);
                var layers=root.Snapshots["AvatarDescriptor"].Fields.Rows("baseAnimationLayers");
                check(layers.First().Children.TextOf("animatorController")=="" &&
                    layers.Single(l=>l.Children.IntOf("type")==5).Children.TextOf("animatorController")!="",
                    "Only the missing controller becomes null during Local Test projection");
            }
            finally {binding.Exit();}
        }
        finally {temp.Delete(true);}
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check,Func<SceneDocument,SceneDocument> project)
    {
        VerifyLayerResize(1,0,check);
        VerifyLayerResize(5,0,check);
        VerifyLayerResize(0,2,check);
        VerifyClipCache(check);
        VerifyMissingBehaviour(check);
        {
            var timed=new UnityEngine.AnimationClip {frameRate=30};
            check(timed.length==1,"Empty animation duration");
            timed.SetCurve("",typeof(UnityEngine.GameObject),"m_IsActive",UnityEngine.AnimationCurve.Constant(0,0,1));
            check(timed.length==0,"A single numeric key has zero duration");
            var slot=UnityEditor.EditorCurveBinding.PPtrCurve("",typeof(UnityEngine.MeshRenderer),"m_Materials.Array.data[0]");
            UnityEditor.AnimationUtility.SetObjectReferenceCurve(timed,slot,[new(){time=1}]);
            check(timed.length==1+1f/30,"Object-reference key includes the last frame");
            timed.ClearCurves();
            check(timed.length==1,"Clearing curves restores empty animation duration");
        }
        {
            const string sdk="Packages/com.vrchat.avatars";
            const string guid="0123456789abcdef0123456789abcdef";
            const string path=sdk+"/Samples/Animation/proxy_example.anim";
            var root=Fixture();
            root.AddSnapshot(new("AvatarClip."+guid+":7400000","AnimationClip",
                [S("name","proxy_example"),S("assetPath",path),N("rate",60),N("stop",1),Vec("curves","Curve",[])]));
            var stage=new MofuRun.SceneBinding(root.Scene);
            stage.Enter();
            try
            {
                var target=stage.Root.transform;
                var label="Effect: "+target+".m_LocalScale.x";
                var machine=new UnityEditor.Animations.AnimatorStateMachine {name=label};
                var layer=new UnityEditor.Animations.AnimatorControllerLayer {name=label,stateMachine=machine};
                check(layer.name=="Effect: "+target.name+" (UnityEngine.Transform).m_LocalScale.x" &&
                    machine.name==label.Replace('.', '_') && machine.AddState("A.B").name=="A_B",
                    "Reactive layer labels preserve dots only in layer names");
                check(UnityEditor.AssetDatabase.FindAssets("t:AnimationClip",[sdk]).Contains(guid) &&
                    UnityEditor.AssetDatabase.GUIDToAssetPath(guid)==path &&
                    UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Motion>(path) is UnityEngine.AnimationClip {name:"proxy_example"},
                    "NDMF can discover imported SDK animation clips by package path");
            }
            finally {stage.Exit();}
        }
        {
            var root=Fixture();
            Skin(root,"Face","Smile");
            F Generic(int type,string property)=>Row("Curve",S("path","Face"),S("property",property),
                F.Group("target","Property",[I("class",type),I("attribute",UnityEngine.Animator.StringToHash(property)),
                    I("custom",0),S("script","")]),
                F.Scalar("keys","float4[]",MemoryMarshal.AsBytes(new float[]{0,0,0,0,1,1,0,0}.AsSpan()).ToArray()));
            root.AddSnapshot(new("AvatarClip.0","AnimationClip",[S("name","Effect"),N("rate",60),N("stop",1),
                Vec("curves","Curve",[Generic(137,"material._Color.g"),Generic(108,"m_Intensity"),Generic(198,"EmissionModule.enabled")])]));
            root.AddSnapshot(Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            var output=project(root.Scene);
            foreach(var doc in new[]{output,project(output)})
            {
                Bundle(doc);
                var avatar=doc.Roots.Single().Snapshots["AvatarDescriptor"];
                check(avatar.Fields.Rows("animationHashSet").Any(entry=>
                    entry.Children.TextOf("name")=="A" &&
                    entry.Children.IntOf("hash")==UnityEngine.Animator.StringToHash("Layer.A")),
                    "MA state hash uses the full merged layer path");
                var targets=doc.Roots.Single().Snapshots.Values.Where(v=>v.TypeName=="AnimationClip")
                    .SelectMany(c=>c.Fields.Rows("curves")).Select(row=>row["target"].Children).ToArray();
                check(targets.Any(t=>t.IntOf("custom")==22 && t.IntOf("attribute")==0x5daf8b71) &&
                    targets.Any(t=>t.IntOf("custom")==25 && t.IntOf("attribute")==0x35929989) &&
                    targets.Any(t=>t.IntOf("custom")==27 && t.IntOf("attribute")==0x40ca81b5),
                    "MA round trip repairs legacy material, light and particle field hashes");
            }
        }
        var hidden=UnityEngine.AnimationCurve.Constant(0,1,float.NaN);
        check(hidden.length==2 && hidden.keys.All(k=>float.IsNaN(k.value) && k.inTangent==0 && k.outTangent==0) &&
            float.IsNaN(hidden.Evaluate(.5f)) && UnityEngine.AnimationCurve.Constant(0,0,float.NaN).length==1,
            "MA hidden scale values have zero tangents");
        foreach(bool trace in new[]{false,true})
        foreach(bool euler in new[]{false,true})
        {
            var root=Fixture();
            var head=root.CreateChild("Armature").CreateChild("Head");
            head.AddBoxCollider(Vector3.One);
            var hat=root.CreateChild("Hat");
            hat.AddMonoBehaviour("42581d8044b64899834d3d515ab3a144",("subPath",Text("Armature/Head")),("attachmentMode",Text("1")));
            var tip=hat.CreateChild("Tip");
            tip.MeshId="mesh";
            tip.MaterialId="mat";
            var expected=UnityEngine.Quaternion.Euler(30,75,-15);
            float[] values=euler?[30,75,-15]:[expected.x,expected.y,expected.z,expected.w];
            var type=euler?"localEulerAnglesRaw":"m_LocalRotation";
            F Curve(float value,int axis)
            {
                float initial=axis==3?1:0;
                return Row("Curve",S("path","Hat/Tip"),S("property",type+"."+"xyzw"[axis]),
                    F.Group("target","Property",[I("class",4),I("attribute",euler?4:2),I("custom",euler?4:0),S("script","")]),
                    F.Scalar("keys","float4[]",MemoryMarshal.AsBytes(new float[]{0,initial,0,0,1,value,0,0}.AsSpan()).ToArray()));
            }
            root.AddSnapshot(new("AvatarClip.0","AnimationClip",[
                S("name","Rotate"),N("rate",60),N("stop",1),Vec("curves","Curve",values.Select(Curve))]));
            root.AddSnapshot(Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            if(trace)root.AddMonoBehaviour(Trace);
            var output=project(root.Scene);
            foreach(var document in new[]{output,project(output)})
            {
                Bundle(document);
                var stage=new MofuRun.SceneBinding(document);
                stage.Enter();
                try
                {
                    var animator=stage.Root.GetComponent<UnityEngine.Animator>();
                    animator.runtimeAnimatorController=stage.Root.GetComponent<Descriptor>().baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    var moved=stage.Objects[tip.Id].transform;
                    check(moved.IsChildOf(stage.Objects[head.Id].transform),"animated object moved by Bone Proxy");
                    animator.Update(1);
                    check(UnityEngine.Quaternion.Angle(moved.localRotation,expected)<.01f,
                        $"saved {type} curve after MA Bone Proxy and Trace={trace}, got {moved.localRotation}");
                }
                finally {stage.Exit();}
            }
        }
        foreach(bool trace in new[]{false,true})
        {
            const string external="aaaabbbbccccddddeeeeffff00001111";
            var root=Fixture();
            var mount=root.CreateChild("Mount");
            Skin(mount,"Face","Smile");
            root.AddSnapshot(Clip("Face"));
            root.AddSnapshot(Controller());
            mount.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("customizeAnimationLayers",Text("1")),("baseAnimationLayers",Sequence(
                    Mapping(("type",Text("0")),("isDefault",Text("0")),("animatorController",Reference(9100000,external,2))))));
            if(trace)root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            for(int pass=0;pass<2;pass++)
            {
                var built=output.Roots.Single();
                var layers=built.Components.Single().Properties["baseAnimationLayers"].Items.ToDictionary(l=>l["type"].Scalar);
                check(layers["0"]["isDefault"].Scalar=="0" && layers["0"]["animatorController"]["guid"].Scalar==external &&
                    built.Snapshots.ContainsKey(layers["5"]["animatorController"]["$snapshot"].Scalar),
                    "MA writes an FX layer without discarding the unresolved base layer");
                if(pass==0)output=run(output,true);
            }
        }
        foreach(bool replace in new[]{false,true})
        {
            var root=Fixture();
            Skin(root,"Face","Smile");
            root.AddSnapshot(Clip("Face"));
            root.AddSnapshot(Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",
                ("animator",Mapping(("$snapshot",Text("AvatarController.1")))),("mergeAnimatorMode",Text(replace?"1":"0")));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("customizeAnimationLayers",Text("1")),("baseAnimationLayers",Sequence(
                    Mapping(("type",Text("5")),("isDefault",Text("0")),
                        ("animatorController",Reference(9100000,"aaaabbbbccccddddeeeeffff00001111",2))))));
            var result=run(root.Scene,replace);
            if(!replace)continue;
            var output=result.Roots.Single();
            var fx=output.Components.Single().Properties["baseAnimationLayers"].Items.Single(l=>l["type"].Scalar=="5");
            check(output.Snapshots.ContainsKey(fx["animatorController"]["$snapshot"].Scalar),
                "Explicit MA replacement can replace an unavailable controller");
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=Fixture();
            if(trace)root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true).Roots.Single();
            check(!output.Snapshots.Values.Any(s=>s.TypeName=="AnimatorController"),
                "SDK-only fallback layers do not override the player's default controllers");
        }
        {
            var root=Fixture();
            root.AddSnapshot(new("AvatarPlayback","PlayableLayers",[
                B("customExpressions",true),B("customizeAnimationLayers",false),
                Link("controller","RuntimeAnimatorController",""),
                Link("expressionsMenu","$VRCExpressionsMenu","AvatarExpressions.Menu"),
                Link("expressionParameters","$VRCExpressionParameters","AvatarExpressions.Parameters")]));
            root.AddSnapshot(new("AvatarExpressions.Menu","VRCExpressionsMenu",[
                S("m_Name","Choices"),Vec("controls","Control",[
                    Row("Control",S("name","Nested"),I("type",103),Link("subMenu","$VRCExpressionsMenu","AvatarExpressions.Menu"))])]));
            root.AddSnapshot(new("AvatarExpressions.Parameters","VRCExpressionParameters",[
                S("m_Name","Choices"),Vec("parameters","Parameter",[
                    Row("Parameter",S("name","Keep"),I("valueType",0),I("bitWidth",5),B("networkSynced",true))])]));
            root.AddMonoBehaviour("934543afe4744213b5621aa13a67e3b4",("PrimaryPlatform",Text("0")),
                ("Parameters",Reference(11400000,"11111111111111111111111111111111",2)));
            root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            for(int i=0;i<2;i++)
            {
                if(i>0)output=run(output,true);
                var assets=output.Roots.Single().Snapshots;
                var descriptor=assets["AvatarDescriptor"];
                var menu=assets[descriptor.Fields.TextOf("expressionsMenu")];
                var param=assets[descriptor.Fields.TextOf("expressionParameters")].Fields.Rows("parameters").Single().Children;
                check(assets["AvatarPlayback"].Fields.Count==1 && descriptor.Fields.FlagOf("customExpressions") &&
                    menu.Fields.Rows("controls").Single().Children.TextOf("subMenu")==menu.Key &&
                    param.TextOf("name")=="Keep" && Convert.ToInt32(param.Find("bitWidth").Value)==5,
                    "Legacy descriptor playback, cyclic menus and SDK bit widths");
                Bundle(output);
            }
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=Fixture();
            var hat=root.CreateChild("Hat");
            hat.Active=false;
            hat.MeshId="mesh";
            hat.MaterialId="mat";
            var item=root.CreateChild("HatSwitch");
            item.AddMonoBehaviour(Installer);
            item.AddMonoBehaviour(Item,("Control",Mapping(("type",Text("102")),("parameter",Mapping(("name",Text("HatParam")))),("value",Text("1")))),("label",Text("Hat")));
            item.AddMonoBehaviour(Toggle,("m_objects",Sequence(Mapping(("Object",Mapping(("targetObject",hat.GameObjectReference))),("Active",Text("1"))))));
            root.AddMonoBehaviour(Parameters,("parameters",Sequence(Mapping(("nameOrPrefix",Text("HatParam")),("remapTo",Text("ShowHat")),("syncType",Text("3")),("saved",Text("1"))))));
            if(trace)root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            for(int i=0;i<2;i++)
            {
                if(i>0)output=run(output,true);
                var avatar=output.Roots.Single();
                var assets=avatar.Snapshots;
                var descriptor=assets["AvatarDescriptor"];
                var menu=assets[descriptor.Fields.TextOf("expressionsMenu")];
                var control=menu.Fields.Rows("controls").Single().Children;
                check(control.TextOf("name")=="Hat" && control.IntOf("type")==102 && control.Rows("parameter").TextOf("name")=="ShowHat","MA menu");
                var param=assets[descriptor.Fields.TextOf("expressionParameters")].Fields.Rows("parameters").Single().Children;
                check(param.TextOf("name")=="ShowHat" && param.FlagOf("saved") && param.IntOf("valueType")==2,"MA parameters");
                var fx=descriptor.Fields.Rows("baseAnimationLayers").Single(r=>r.Children.IntOf("type")==5);
                check(assets[fx.Children.TextOf("animatorController")].Fields.Rows("layers").Count>0,"MA FX");
                check(avatar.Find("Hat")!=null && assets.Values.Where(s=>s.TypeName=="AnimationClip")
                    .SelectMany(s=>s.Fields.Rows("curves")).Any(c=>c.Children.TextOf("path")=="Hat" && c.Children.TextOf("property")=="m_IsActive"),"MA animated toggle");
                Bundle(output);
            }
        }

        foreach(bool trace in new[]{false,true})
        foreach(var target in new[]{"merge","tree","root"})
        {
            var root=Fixture();
            var mount=root.CreateChild("Mount");
            var face=Skin(mount,"Face","Smile");
            var accessory=Skin(mount,"Accessory","Smile2");
            accessory.AddMonoBehaviour("6fd7cab7d93b403280f2f9da978d8a4f",
                ("Bindings",Sequence(Mapping(("ReferenceMesh",Mapping(("targetObject",face.GameObjectReference))),
                    ("Blendshape",Text("Smile")),("LocalBlendshape",Text("Smile2"))))));
            root.AddSnapshot(Clip(target=="root"?"Mount/Face":"Face"));
            if(target=="tree")
                mount.AddMonoBehaviour("229dd561ca024a6588e388160921a70f",("BlendTree",Mapping(("$snapshot",Text("AvatarClip.0")))));
            else
            {
                root.AddSnapshot(Controller());
                if(target=="merge")mount.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
                else root.AddSnapshot(new("AvatarPlayback","PlayableLayers",[Link("controller","RuntimeAnimatorController","AvatarController.1")]));
            }
            if(trace)root.AddMonoBehaviour(Trace,("mergeSkinnedMesh",Text("0")));
            var output=run(root.Scene,true);
            var avatar=output.Roots.Single();
            var assets=avatar.Snapshots;
            var controller=target=="root" ? assets["AvatarPlayback"].Fields.TextOf("controller") :
                assets["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==5).Children.TextOf("animatorController");
            var curves=assets[controller].Fields.Rows("clips")
                .SelectMany(link=>assets[link.GetValue<string>()].Fields.Rows("curves")).ToArray();
            foreach(var (id,name) in new[]{(face.Id,"Smile"),(accessory.Id,"Smile2")})
            {
                var node=output.Nodes.Single(n=>n.Id==id);
                check(node.Deformation.Frames.Any(f=>f.Name==name),"Animated shape retained "+target+" "+name);
                if(trace)check(!node.Deformation.Frames.Any(f=>f.Name=="Unused"),"T&O unused shape removed");
                check(curves.Any(c=>c.Children.TextOf("property")=="blendShape."+name &&
                    avatar.Find(c.Children.TextOf("path"))?.Id==id),"Retargeted "+target+" curve "+name);
            }
            Bundle(output);
            Bundle(run(output,true));
        }
    }

    internal static SceneNode Skin(SceneNode parent,string name,string animated)
    {
        var node=parent.CreateChild(name);
        node.MeshId="mesh";
        node.MaterialId="mat";
        node.SetDeformation([new(parent.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],
            [new(animated,100,[Vector3.UnitX,Vector3.Zero,Vector3.UnitY]),
             new("Unused",100,[Vector3.Zero,Vector3.Zero,Vector3.UnitZ])],parent.Id);
        return node;
    }

    internal static ObjectSnapshot Clip(string path, float startWeight = 0)=>new("AvatarClip.0","AnimationClip",[
        S("name","Smile"),N("rate",60),N("stop",1),Vec("curves","Curve",[
            Row("Curve",S("path",path),S("property","blendShape.Smile"),
                F.Group("target","Property",[I("class",137),I("attribute",UnityEngine.Animator.StringToHash("Smile")),I("custom",20),S("script","")]),
                F.Scalar("keys","float4[]",MemoryMarshal.AsBytes(new float[]{0,startWeight,0,0,1,100,0,0}.AsSpan()).ToArray()))
        ])
    ]);
    internal static ObjectSnapshot Controller()=>new("AvatarController.1","AnimatorController",[
        S("name","Test"),Vec("layers","Layer",[Row("Layer",S("name","Layer"),N("weight",1),
            Vec("machines","Machine",[Row("Machine",I("parent",-1),I("default",0),S("path","Layer"))]),
            Vec("states","State",[Row("State",S("name","A"),I("machine",0),
                Vec("motions","Motion",[Row("Motion",I("type",-1),Link("clip","AnimationClip","AvatarClip.0"))]))]))])
    ]);
}
