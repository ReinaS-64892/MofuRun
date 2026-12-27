using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf.reporting;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;
using Layer=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer;
using LayerType=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<LayerType,Layer> defaultLayers=new();
    VRCAvatarDescriptor buildDescriptor;

    // NDMF virtualizes all SDK layers and marks each committed controller
    // custom. Restore untouched placeholders once plugins have finished,
    // including when MA invokes AvatarProcessor directly.
    internal static void TrackDefaultLayers(BuildEvent evt)
    {
        if(Active is not {} scene)return;
        if(evt is BuildEvent.BuildStarted begin)
        {
            scene.defaultLayers.Clear();
            var descriptor=scene.buildDescriptor=begin.AvatarRoot.GetComponent<VRCAvatarDescriptor>();
            if(!descriptor)return;
            foreach(var layer in (descriptor.baseAnimationLayers??[]).Concat(descriptor.specialAnimationLayers??[]))
                if(layer.isDefault && !layer.animatorController)scene.defaultLayers[layer.type]=layer;
        }
        else if(evt is BuildEvent.BuildEnded && scene.buildDescriptor)
        {
            void Restore(Layer[] layers)
            {
                if(layers==null)return;
                for(int i=0;i<layers.Length;i++)
                {
                    ref var layer=ref layers[i];
                    if(!scene.defaultLayers.TryGetValue(layer.type,out var original) ||
                        layer.animatorController is not AnimatorController controller ||
                        controller.name!=DefaultControllers.Name(layer.type.ToString()) ||
                        controller.parameters.Length!=0 || HasContent(controller))continue;
                    layer.animatorController=null;
                    layer.isDefault=true;
                    layer.mask=original.mask;
                }
            }
            Restore(scene.buildDescriptor.baseAnimationLayers);
            Restore(scene.buildDescriptor.specialAnimationLayers);
            scene.defaultLayers.Clear();
            scene.buildDescriptor=null;
        }
    }
}
