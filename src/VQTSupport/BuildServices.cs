// SPDX-License-Identifier: AGPL-3.0-or-later
using KRT.VRCQuestTools.Models;
using KRT.VRCQuestTools.Models.VRChat;

namespace KRT.VRCQuestTools;

internal static class VRCQuestTools
{
    internal static ComponentRemover ComponentRemover { get; } = new();
    // The converter caches generated textures. Never share them across avatar builds.
    internal static AvatarConverter AvatarConverter => new(new());
}
