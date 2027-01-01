// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Ndmf;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace MofuRun;

internal static class QuestEditorComponents
{
    // Unity normally runs these through SDK callbacks and ExecuteInEditMode.
    internal static void ApplyEditorComponents(GameObject root)
    {
        if (root.GetComponentInChildren<FallbackAvatar>(true))
            Debug.LogWarning("VQT Fallback Avatar detected. MofuRun does not update the fallback tag after upload.");
        foreach (var remover in root.GetComponentsInChildren<VertexColorRemover>(true))
            remover.RemoveVertexColor();
    }

    internal static void ValidateSettings(GameObject root)
    {
        if (NdmfHelper.ResolveBuildTarget(root)!=KRT.VRCQuestTools.Models.BuildTarget.Android) return;
        var settings = root.GetComponentsInChildren<AvatarConverterSettings>(true);
        if (settings.Length>0 && (settings.Length!=1 || settings[0].gameObject!=root || !root.GetComponent<VRCAvatarDescriptor>()))
            throw new InvalidDataException("VQT Avatar Converter Settings requires one instance on the avatar descriptor root.");
    }
}
