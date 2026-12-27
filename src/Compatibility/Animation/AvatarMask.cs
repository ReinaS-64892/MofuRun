// SPDX-License-Identifier: AGPL-3.0-or-later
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
