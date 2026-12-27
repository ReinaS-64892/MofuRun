using System;
using System.Linq;
using Unilacrum;
using UnityEngine;
using static MofuRun.PlaybackFields;

namespace UnityEngine
{
    public enum AvatarMaskBodyPart
    {
        Root,Body,Head,LeftLeg,RightLeg,LeftArm,RightArm,LeftFingers,RightFingers,
        LeftFootIK,RightFootIK,LeftHandIK,RightHandIK,LastBodyPart
    }

    public partial class AvatarMask
    {
        public bool GetHumanoidBodyPartActive(AvatarMaskBodyPart part)=>body[(int)part];
        public void SetHumanoidBodyPartActive(AvatarMaskBodyPart part,bool active)=>body[(int)part]=active;
    }
}

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        // The three hand gesture layer references in AAO's HAOLAN-GestureHand
        // fixture point to the SDK package. Model only their humanoid roles.
        // Supplied .mask files always take precedence.
        ObjectSnapshot GestureMask(string guid,string key)
        {
            if(Root.Node.Snapshots.TryGetValue("AvatarMask."+guid+":31900000",out var existing))
            {
                var copy=existing.Data.Clone();
                copy.Key=key;
                return new(copy);
            }
            var (name,part)=guid switch
            {
                "b2b8bad9583e56a46a3e21795e96ad92"=>("AllParts",AvatarMaskBodyPart.LastBodyPart),
                "7ff0199655202a04eb175de45a6e078a"=>("Left Hand",AvatarMaskBodyPart.LeftFingers),
                "903ce375d5f609d44b9f00b425d6eda9"=>("Right Hand",AvatarMaskBodyPart.RightFingers),
                _=>(null,default(AvatarMaskBodyPart))
            };
            if(name==null)return null;
            Debug.LogWarning($"Using SDK gesture mask stub '{name}' ({guid}). Supply the original .mask via --assets for exact values.");
            var body=Enumerable.Range(0,(int)AvatarMaskBodyPart.LastBodyPart)
                .Select(i=>B("data",part==AvatarMaskBodyPart.LastBodyPart || (int)part==i));
            return new(key,"AvatarMask",[S("name",name),Vec("body","bool",body),Vec("transforms","TransformMask",[])]);
        }
    }
}
