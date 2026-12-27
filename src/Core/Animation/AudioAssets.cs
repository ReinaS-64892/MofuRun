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
    // Convert source WAV pointers before creating component and behaviour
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
            if(!resourceFiles.TryGetValue(link.Guid,out string path) ||
                !path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))return null;
            Root.Node.AddSnapshot(Wave.Read(path,key));
            playbackInputs.Add(key);
            return key;
        }

        foreach(var audio in Root.GetComponentsInChildren<AudioSource>(true))
        {
            if(audio.Source==null)continue;
            foreach(string name in new[]{"m_audioClip","m_Resource"})
                if(Field(audio.Source.Properties,name) is {} raw && Resolve(raw) is {Length:>0} key &&
                    Field(raw,"$snapshot")==null)
                    audio.Source.SetField(name,V.Mapping(("$snapshot",V.Text(key))));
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

    static AudioClip ReadAudio(ObjectSnapshot data)
    {
        int channels=data.Fields.IntOf("channels"),rate=data.Fields.IntOf("frequency");
        if(channels is not (1 or 2) || rate is <4000 or >192000 ||
            data.Fields.Find("pcm16")?.Value is not ReadOnlyMemory<byte> pcm || pcm.IsEmpty || pcm.Length%(2*channels)!=0)
            throw new InvalidDataException("Invalid AudioClip "+data.Key);
        return new AudioClip{channels=channels,frequency=rate,samples=pcm.Length/(2*channels)};
    }
}
