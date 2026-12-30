using System;
using System.Linq;
using System.IO;
using UnityEngine;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using V=Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Convert source audio pointers before creating component and behaviour
    // objects. An unresolved external is retained in its original record.
    void ImportAudio()
    {
        string Resolve(V value)
        {
            if(Field(value,"$snapshot") is {} existing)return existing.Scalar;
            if(Field(value,"fileID")==null)return null;
            var link=new ResourceReference(value);
            if(link.IsNull)return "";
            if(link.FileId!=8300000 || link.IsLocal)return null;
            string key="AvatarAudio."+link.Guid+":"+link.FileId;
            if(Root.Node.Snapshots.ContainsKey(key))return key;
            if(!resourceFiles.TryGetValue(link.Guid,out string path))return MissingOptionalAsset(link,"audio clip")?"":null;
            var clip=Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".wav"=>Wave.Read(path,key),
                ".mp3"=>ReadMp3(path,key),
                ".ogg"=>ReadVorbis(path,key),
                _=>null
            };
            if(clip==null)return null;
            Root.Node.AddSnapshot(clip);
            playbackInputs.Add(key);
            return key;
        }

        foreach(var audio in Root.GetComponentsInChildren<AudioSource>(true))
        {
            if(audio.Source==null)continue;
            foreach(string name in new[]{"m_audioClip","m_Resource"})
                if(Field(audio.Source.Properties,name) is {} raw && Field(raw,"$snapshot")==null &&
                    Resolve(raw) is {} key && (key.Length!=0 || !new ResourceReference(raw).IsNull))
                    audio.Source.SetField(name,key.Length==0?V.Reference(0):V.Mapping(("$snapshot",V.Text(key))));
        }
        foreach(var data in Root.Node.Snapshots.Values.Where(s=>s.TypeName==nameof(VRCAnimatorPlayAudio)).ToArray())
        {
            if(data.Fields.Find("Clips") is not {IsArray:true} clips || clips.Children.All(c=>c.IsReference))continue;
            var entries=clips.Children.Select(f=>Resolve(SnapshotValue(f)) is {} id ? Link("data","AudioClip",id) : f).ToArray();
            if(!entries.Any(f=>f.IsReference))continue;
            var updated=Vec("Clips",entries.All(f=>f.IsReference)?"PPtr<AudioClip>":"Record",entries);
            Store(new(data.Key,data.TypeName,data.Fields.Select(f=>f.Name=="Clips"?updated:f),
                data.TypeNamespace,data.AssemblyName,data.MonoScriptAssemblyName));
        }
    }

    static ObjectSnapshot ReadMp3(string path,string key)
    {
        using var stream=File.OpenRead(path);
        using var decoder=new NLayer.MpegFile(stream);
        return DecodeAudio(path,key,"MP3",decoder.Channels,decoder.SampleRate,decoder.ReadSamples);
    }

    static ObjectSnapshot ReadVorbis(string path,string key)
    {
        using var stream=File.OpenRead(path);
        using var decoder=new NVorbis.VorbisReader(stream,false);
        return DecodeAudio(path,key,"Ogg Vorbis",decoder.Channels,decoder.SampleRate,decoder.ReadSamples);
    }

    static ObjectSnapshot DecodeAudio(string path,string key,string format,int channels,int rate,Func<float[],int,int,int> read)
    {
        if(channels is not (1 or 2) || rate is <4000 or >192000)
            throw new InvalidDataException($"Unsupported {format} channel count or sample rate.");
        using var pcm=new MemoryStream();
        using var writer=new BinaryWriter(pcm);
        var buffer=new float[8192];
        int count;
        while((count=read(buffer,0,buffer.Length))>0)
        {
            if(pcm.Length+count*2>ScenePackage.AvatarSceneLimit)
                throw new InvalidDataException($"Decoded {format} exceeds the avatar scene limit.");
            foreach(float sample in buffer.AsSpan(0,count))
            {
                if(!float.IsFinite(sample))throw new InvalidDataException($"Invalid {format} sample.");
                writer.Write((short)Math.Clamp(MathF.Round(sample*32768),short.MinValue,short.MaxValue));
            }
        }
        if(pcm.Length==0 || pcm.Length%(channels*2)!=0)throw new InvalidDataException($"Incomplete {format} audio.");
        return new(key,"AudioClip",[S("name",Path.GetFileNameWithoutExtension(path)),I("channels",channels),
            I("frequency",rate),F.Scalar("pcm16","bytes",pcm.ToArray())]);
    }

    static AudioClip ReadAudio(ObjectSnapshot data)
    {
        int channels=data.Fields.IntOf("channels"),rate=data.Fields.IntOf("frequency");
        if(channels is not (1 or 2) || rate is <4000 or >192000 ||
            data.Fields.Find("pcm16")?.Value is not ReadOnlyMemory<byte> pcm || pcm.IsEmpty || pcm.Length%(2*channels)!=0)
            throw new InvalidDataException("Invalid AudioClip "+data.Key);
        return new AudioClip{channels=channels,frequency=rate,samples=pcm.Length/(2*channels)};
    }
}
