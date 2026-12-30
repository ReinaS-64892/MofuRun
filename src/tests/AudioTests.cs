using System;
using System.IO;
using System.Linq;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

internal static class AudioTests
{
    const string Guid="3800dbab66994affb8a921e0023dbc29";
    static readonly ComponentValue Wave=Reference(8300000,Guid);

    static void Write(string path,int encoding,int bits,byte[] bytes)
    {
        using var stream=File.Create(path);
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(46+bytes.Length);
        w.Write("WAVEJUNK"u8);
        w.Write(1);
        w.Write((short)5);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)encoding);
        w.Write((short)2);
        w.Write(44100);
        int stride=bits/4;
        w.Write(44100*stride);
        w.Write((short)stride);
        w.Write((short)bits);
        w.Write("data"u8);
        w.Write(bytes.Length);
        w.Write(bytes);
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            string path=Path.Combine(dir.FullName,"test.wav");
            File.WriteAllText(path+".meta","guid: "+Guid+"\n");
            var source=new SceneDocument();
            var node=source.CreateGameObject("Avatar").CreateChild("Sound");
            node.AddComponent(82,"AudioSource",("m_audioClip",Wave),("m_Volume",Text(".5")));
            node.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",1610797297,("Near",Text(".05")),("Far",Text("10")));
            byte[] pcm16=[0,128,0,64,0,0,0,192];
            foreach(var (format,bits,data) in new (int,int,byte[])[]
            {
                (1,8,[0,192,128,64]),(1,16,pcm16),(1,24,[0,0,128,0,0,64,0,0,0,0,0,192]),
                (1,32,[0,0,0,128,0,0,0,64,0,0,0,0,0,0,0,192]),
                (3,32,[0,0,128,191,0,0,0,63,0,0,0,0,0,0,0,191])
            })
            {
                Write(path,format,bits,data);
                var package=run(source,true,["--assets",dir.FullName,"--trace-and-optimize"]);
                var voice=package.Nodes.Single(n=>n.Id==node.Id);
                var id=voice.Components.Single(c=>c.ClassId==82).Properties["m_audioClip"]["$snapshot"].Scalar;
                var clip=package.Roots.Single().Snapshots[id].Fields;
                check(clip.IntOf("frequency")==44100 && clip.IntOf("channels")==2 &&
                    clip.Find("pcm16").GetValue<ReadOnlyMemory<byte>>().Span.SequenceEqual(pcm16),
                    "WAV interleaved conversion "+(format,bits));
                var projected=run(package,true,["--project-components"]);
                var settings=projected.Nodes.Single(n=>n.Id==node.Id).Snapshots.Values;
                var audio=settings.Single(s=>s.TypeName=="AudioSource").Fields;
                check(audio.TextOf("m_audioClip")=="" && audio.TextOf("m_Resource")==id && audio.FloatOf("m_Volume")==.5f &&
                    settings.Single(s=>s.TypeName=="VRCSpatialAudioSource").Fields.FloatOf("Far")==10,
                    "Projected audio and spatial settings");
                PlaybackTests.Bundle(projected);
                PlaybackTests.Bundle(run(projected,true,["--trace-and-optimize"]));
            }
            var root=PlaybackTests.Fixture();
            var group=root.CreateChild("Group");
            group.CreateChild("Voice").AddComponent(82,"AudioSource",("m_audioClip",Wave));
            group.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            root.AddSnapshot(new("AvatarBehaviour.Audio","VRCAnimatorPlayAudio",[
                S("SourcePath","Voice"),S("ParameterName","Index"),S("playbackIndex","2"),S("m_Enabled","1"),
                SnapshotField.Group("Volume","Record",[S("x","0.2"),S("y","0.7")]),
                B("PlayOnEnter",true),B("Loop",true),N("DelayInSeconds",.25f),
                Vec("Clips","Record",[Row("Record",S("fileID","8300000"),S("guid",Guid))])]));
            root.AddSnapshot(new("AvatarController.1","AnimatorController",[
                S("name","Audio"),Vec("layers","Layer",[Row("Layer",S("name","Voice"),N("weight",1),
                    Vec("machines","Machine",[Row("Machine",I("parent",-1),I("default",0),S("path","Voice"))]),
                    Vec("states","State",[Row("State",S("name","Cue"),I("machine",0),
                        Vec("behaviours","PPtr<StateMachineBehaviour>",[Link("data","StateMachineBehaviour","AvatarBehaviour.Audio")]))]))])]));
            var pending=run(root.Scene,true,[]);
            var cue=pending.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="VRCAnimatorPlayAudio");
            check(cue["Clips"].Children.Single()["guid"].GetValue<string>()==Guid,"PlayAudio retains unresolved clip GUID");
            var empty=dir.CreateSubdirectory("Empty");
            empty.CreateSubdirectory("Assets");
            var missing=new MofuRun.SceneBinding(new SceneDocument(pending.Manifest,pending.Data.Clone()),
                empty.FullName,project:true,tolerateMissing:true);
            missing.ProjectComponents(true);
            var absent=missing.Scene.Nodes.SelectMany(n=>n.Snapshots.Values).ToArray();
            check(absent.Single(s=>s.TypeName=="AudioSource").Fields.TextOf("m_Resource")=="" &&
                absent.Single(s=>s.TypeName=="VRCAnimatorPlayAudio")["Clips"].Children.Single().GetValue<string>()=="",
                "Local Test clears missing audio on the source and state behaviour");
            var result=run(pending,true,["--assets",dir.FullName]);
            result=run(result,true,["--trace-and-optimize"]);
            var built=result.Roots.Single();
            var behaviour=built.Snapshots.Values.Single(s=>s.TypeName=="VRCAnimatorPlayAudio").Fields;
            var key=built.Snapshots.Values.Single(s=>s.TypeName=="AudioClip").Key;
            var player=built.Find(behaviour.TextOf("SourcePath")).Components.Single(c=>c.ClassId==82);
            check(behaviour.Rows("Clips").Single().GetValue<string>()==key && behaviour.TextOf("ParameterName")=="Index" &&
                player.Properties["m_audioClip"]["$snapshot"].Scalar==key,"PlayAudio and AudioSource share the remapped WAV");
            check(behaviour.IntOf("playbackIndex")==2 && behaviour.FlagOf("m_Enabled") &&
                behaviour.Find("Volume").Children.FloatOf("x")==.2f && behaviour.Find("Volume").Children.FloatOf("y")==.7f,
                "PlayAudio preserves serialized state and volume range");
            var scene=new MofuRun.SceneBinding(result);
            scene.Enter();
            try
            {
                var animator=scene.Root.GetComponent<UnityEngine.Animator>();
                animator.runtimeAnimatorController=scene.Root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>()
                    .baseAnimationLayers.Single(l=>l.type==VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType.FX).animatorController;
                var audio=scene.Root.GetComponentInChildren<UnityEngine.AudioSource>(true);
                audio.clip=null;
                animator.Update(.125f);
                check(audio.clip && audio.clip.samples==2 && !audio.isPlaying && audio.loop,"PlayAudio assigns the remapped WAV with a delay");
                animator.Update(.25f);
                check(audio.isPlaying && audio.time>=0 && audio.time<audio.clip.length,"Looped PlayAudio after MA and AAO");
                audio.enabled=false;
                scene.FlushSdkFields();
                check(player.Properties["m_Enabled"].Scalar=="0","changed AudioSource.enabled survives raw write-back");
                scene.ProjectComponents();
                var projected=scene.Root.GetComponentInChildren<UnityEngine.AudioSource>(true).gameObject.Node
                    .Snapshots.Values.Single(s=>s.TypeName=="AudioSource");
                check(!projected.Fields.FlagOf("m_Enabled",true) && projected.Fields.TextOf("m_Resource")==key,
                    "player component keeps both the audio resource and the NDMF enabled state");
            }
            finally {scene.Exit();}
            PlaybackTests.Bundle(result);
            // Three silent MPEG-1 Layer III frames, 128 kb/s, no padding.
            string mp3=Path.ChangeExtension(path,"mp3");
            File.Move(path+".meta",mp3+".meta");
            foreach(bool mono in new[]{true,false})
            {
                var frame=new byte[417];
                frame[0]=0xff;frame[1]=0xfb;frame[2]=0x90;frame[3]=mono?(byte)0xc0:(byte)0;
                File.WriteAllBytes(mp3,[..frame,..frame,..frame]);
                var decoded=run(pending,true,["--assets",dir.FullName,"--project-components"]);
                var sound=decoded.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="AudioClip");
                var audio=decoded.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="AudioSource");
                var play=decoded.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="VRCAnimatorPlayAudio");
                check(sound.Fields.IntOf("frequency")==44100 && sound.Fields.IntOf("channels")== (mono?1:2) &&
                    sound["pcm16"].GetValue<ReadOnlyMemory<byte>>().Length>0 &&
                    audio.Fields.TextOf("m_Resource")==sound.Key && play["Clips"].Children.Single().GetValue<string>()==sound.Key,
                    "Share one MP3 clip between controller and AudioSource");
                PlaybackTests.Bundle(decoded);
            }
            File.WriteAllBytes(mp3,[1,2,3]);
            run(source,false,["--assets",dir.FullName]);
            string ogg=Path.ChangeExtension(path,"ogg");
            File.Move(mp3+".meta",ogg+".meta");
            // 100 ms of synthetic mono silence, encoded with libvorbis.
            File.Copy(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/Silence.ogg"),ogg);
            var vorbis=run(pending,true,["--assets",dir.FullName,"--project-components"]);
            var vorbisClip=vorbis.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="AudioClip");
            var vorbisPlayer=vorbis.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="AudioSource");
            check(vorbisClip.Fields.IntOf("frequency")==8000 && vorbisClip.Fields.IntOf("channels")==1 &&
                vorbisClip["pcm16"].GetValue<ReadOnlyMemory<byte>>().Length==1600 && vorbisPlayer.Fields.TextOf("m_Resource")==vorbisClip.Key,
                "Ogg Vorbis retains the sample count and player reference");
            PlaybackTests.Bundle(vorbis);
            File.WriteAllBytes(ogg,[1,2,3]);
            run(source,false,["--assets",dir.FullName]);
            File.Move(ogg+".meta",path+".meta");
            Write(path,1,16,[0,0]);
            run(source,false,["--assets",dir.FullName]);
            var unresolved=run(source,true,[]);
            check(unresolved.Nodes.Single(n=>n.Id==node.Id).Components.Single(c=>c.ClassId==82)
                .Properties["m_audioClip"]["guid"].Scalar==Guid,"Unresolved sound retains its external pointer");
        }
        finally {dir.Delete(true);}
    }
}
