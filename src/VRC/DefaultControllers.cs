using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.Animations;

namespace MofuRun;

// Match NDMF's package paths and AAO's CachedGuidLoader references to
// the same controller. Only editor YAML supplied by the caller is read.
internal static class DefaultControllers
{
    static readonly Dictionary<string,string> layers=new(StringComparer.OrdinalIgnoreCase)
    {
        ["4e4e1a372a526074884b7311d6fc686b"]="Base",
        ["573a1373059632b4d820876efe2d277f"]="Additive",
        ["404d228aeae421f4590305bc4cdaba16"]="Gesture",
        ["3e479eeb9db24704a828bffb15406520"]="Action",
        ["d40be620cf6c698439a2f0a5144919fe"]="FX",
        ["1268460c14f873240981bf15aa88b21a"]="Sitting",
        ["00121b5812372b74f9012473856d8acf"]="TPose",
        ["a9b90a833b3486e4b82834c9d1f7c4ee"]="IKPose",
    };
    internal static IEnumerable<string> Guids=>layers.Keys;

    internal static string Name(string layer)=>"vrc_AvatarV3"+(layer switch
    {
        "Base"=>"LocomotionLayer","Additive"=>"IdleLayer","Gesture"=>"HandsLayer","FX"=>"FaceLayer",
        "TPose" or "IKPose"=>"Utility"+layer,_=>layer+"Layer"
    });

    internal static AnimatorController Lookup(string path)
    {
        var key=Path.GetFileName(path);
        if(!layers.ContainsKey(key))
        {
            key=layers.FirstOrDefault(p=>Name(p.Value)+".controller"==key).Key;
            if(key==null)return null;
        }
        return SceneBinding.Active?.GetDefaultController(key,layers[key])??Placeholder(layers[key]);
    }

    // Empty-motion states keep FX slots addressable after MA's layer cleanup.
    internal static AnimatorController Placeholder(string layer)
    {
        AnimatorControllerLayer Slot(string name,bool keep=false)
        {
            var machine=new AnimatorStateMachine();
            if(keep)
            {
                machine.defaultState=machine.AddState("Idle");
                machine.defaultState.sdkLayerPlaceholder=true;
            }
            return new(){name=name,stateMachine=machine,defaultWeight=1};
        }
        return new AnimatorController { name=Name(layer),
            layers=layer=="FX" ? [Slot("Base Layer"),Slot("Eyes",true),Slot("FaceMood",true)] : [Slot(layer+"0")] };
    }
}

internal sealed partial class SceneBinding
{
    readonly Dictionary<string,AnimatorController> controllerDefaults=new(StringComparer.OrdinalIgnoreCase);

    internal AnimatorController GetDefaultController(string guid,string layer)
    {
        if(controllerDefaults.TryGetValue(guid,out var existing))return existing;
        var controller=assetAliases.GetValueOrDefault(guid+":9100000") is AnimatorController asset ?
            new AnimatorController
            {
                name=asset.name,layers=asset.layers,parameters=asset.parameters,Imported=true,Origin=asset.Origin
            } : DefaultControllers.Placeholder(layer);
        controllerDefaults.Add(guid,controller);
        return controller;
    }

    // AAO caches these handles across editor callbacks. Mark just the
    // per-build wrappers as unloaded so a later project resolves its own data.
    void ReleaseDefaultControllers()
    {
        foreach(var controller in controllerDefaults.Values)controller.destroyed=true;
        controllerDefaults.Clear();
    }
}
