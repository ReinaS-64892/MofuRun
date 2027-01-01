// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using KRT.VRCQuestTools.Models;
using KRT.VRCQuestTools.Models.VRChat;
using KRT.VRCQuestTools.Utils;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace KRT.VRCQuestTools
{
    internal static class VRCQuestTools
    {
        internal static ComponentRemover ComponentRemover { get; } = new();
        internal static AvatarConverter AvatarConverter { get; set; }
    }
}

namespace KRT.VRCQuestTools.Models
{
    internal static class VRCQuestToolsSettings
    {
        // The pass reads the localization resource but never uses it.
        internal static object I18nResource => null;
        internal static bool IsCheckTextureFormatOnStandaloneEnabled => false;
    }
}

namespace KRT.VRCQuestTools.Models.VRChat
{
    // Inspect the live, build-local controllers so later passes see converted materials.
    internal sealed class VRChatAvatar(VRCAvatarDescriptor descriptor)
    {
        internal GameObject Root => descriptor.gameObject;
        internal AnimationClip[] Clips => Root.GetComponentsInChildren<Animator>(true)
            .Select(a=>a.runtimeAnimatorController)
            .Concat(descriptor.baseAnimationLayers.Concat(descriptor.specialAnimationLayers)
                .Where(l=>!l.isDefault).Select(l=>l.animatorController))
            .Where(c=>c).SelectMany(c=>c.animationClips)
            .Where(c=>c && !VRCSDKUtility.IsExampleAsset(c)).Distinct().ToArray();
        internal Material[] Materials => Root.GetComponentsInChildren<Renderer>(true)
            .SelectMany(r=>r.sharedMaterials).Concat(Clips.SelectMany(c=>UnityAnimationUtility.GetMaterials(c)))
            .Where(m=>m).Distinct().ToArray();
    }

    // Core owns the ScenePackage bindings. The upstream pass supplies its NDMF registry callbacks.
    internal abstract class AvatarConverter
    {
        internal sealed class ProgressCallback
        {
            internal Action<int,int,Material,Material> onTextureProgress;
            internal Action<int,int,AnimationClip,AnimationClip> onAnimationClipProgress;
            internal Action<int,int,RuntimeAnimatorController,RuntimeAnimatorController> onRuntimeAnimatorProgress;
        }

        internal abstract void PrepareConvertForQuestInPlace(VRChatAvatar avatar);
        internal abstract void PrepareModularAvatarComponentsInPlace(VRChatAvatar avatar);
        internal abstract void ConvertForQuestInPlace(VRChatAvatar avatar, ComponentRemover remover,
            bool saveAssets, string path, ProgressCallback progress);
    }
}
