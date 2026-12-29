using System;
using System.Collections.Generic;
using Unilacrum;
using UnityEngine;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // https://creators.vrchat.com/avatars/#proxy-animations
    // VRChat replaces proxies by name. Keep one identity for each SDK
    // reference across scenes, as NDMF caches the set of special motions.
    // No sample curves are included. Never substitute an unrelated clip.
    static readonly Dictionary<string,AnimationClip> proxyMotions=new(StringComparer.OrdinalIgnoreCase)
    {
        // AAO ApplyObjectMappingTest, MA MergeAnimatorTests/ProxyAnim
        ["806c242c97b686d4bac4ad50defd1fdb"]=Proxy("806c242c97b686d4bac4ad50defd1fdb","proxy_afk"),
        ["645a7092829eff9478fb3a29f959a6fa"]=Proxy("645a7092829eff9478fb3a29f959a6fa","proxy_tpose")
    };

    static AnimationClip Proxy(string guid,string name)=>new()
    {
        name=name,Imported=true,
        Origin=new ObjectSnapshot("AvatarClip."+guid+":7400000","AnimationClip",[
            S("name",name),S("assetPath","Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/"+name+".anim"),
            S("sdkProxy",guid),N("rate",60),N("stop",0),Vec("curves","Curve",[])])
    };

    // NDMF discovers marker motions by searching the SDK package. Expose
    // the imported .anim itself so all playables keep the same reference.
    void RegisterSdkClip(AnimationClip clip)
    {
        const string prefix="AvatarClip.";
        const string suffix=":7400000";
        var key=clip.Origin.Key;
        if(!key.StartsWith(prefix,StringComparison.Ordinal) || !key.EndsWith(suffix,StringComparison.Ordinal))return;
        var guid=key[prefix.Length..^suffix.Length];
        var path=clip.Origin.Fields.TextOf("assetPath");
        if(Guid.TryParseExact(guid,"N",out _) && path.StartsWith("Packages/com.vrchat.avatars/",StringComparison.Ordinal)
            && path.EndsWith(".anim",StringComparison.OrdinalIgnoreCase))
            RegisterAssetPath(guid,path,clip);
    }

    void RegisterProxies()
    {
        foreach(var (guid,clip) in proxyMotions)
            if(!resourceFiles.ContainsKey(guid))RegisterAssetPath(guid,clip.Origin.Fields.TextOf("assetPath"),clip);
    }

    static ObjectSnapshot ProxySnapshot(string guid,string key)
    {
        if(!proxyMotions.TryGetValue(guid,out var clip))return null;
        return new ObjectSnapshot(key,"AnimationClip",clip.Origin.Fields);
    }

    static AnimationClip ProxyIdentity(ObjectSnapshot data)
    {
        var fields=data.Fields;
        if(data.TypeName!="AnimationClip" || !proxyMotions.TryGetValue(fields.TextOf("sdkProxy"),out var proxy))return null;
        if(proxy.Origin.Key!=data.Key || fields.TextOf("name")!=proxy.name || fields.Rows("curves").Count!=0 ||
            fields.Rows("events").Count!=0 || fields.Rows("materialCurves").Count!=0)return null;
        return proxy;
    }
}
