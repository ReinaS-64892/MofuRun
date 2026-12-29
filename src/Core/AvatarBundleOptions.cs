// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.AssetBundle;

namespace MofuRun;

/// <summary>Prepare a PC avatar for offline verification. Neither mode contacts VRChat.</summary>
public sealed class AvatarBundleOptions
{
    readonly string containerId;
    public bool Anonymous { get; }

    AvatarBundleOptions(string id, bool anonymous)
    {
        if (!AvatarProfile.IsValidContainerId(id))
            throw new ArgumentException("Expected a canonical avatar container ID.");
        containerId = id;
        Anonymous = anonymous;
    }

    /// <summary>Use a new temporary container and leave the player blueprint empty.
    /// A verifier can supply its own temporary container ID.</summary>
    public static AvatarBundleOptions Check(string? temporaryId = null) =>
        new(temporaryId ?? $"avtr_{Guid.NewGuid():D}", true);

    /// <summary>Require an existing, matching PipelineManager. Does not assign IDs.</summary>
    public static AvatarBundleOptions Assigned(string blueprintId) => new(blueprintId, false);

    internal AvatarProfile Prepare(SceneNode root)
    {
        root.Snapshots.TryGetValue("PipelineManager", out var pipeline);
        if (!Anonymous)
        {
            if (pipeline == null || pipeline.Fields.SingleOrDefault(f => f.Name == "blueprintId")?.GetValue<string>() != containerId)
                throw new InvalidDataException("The input must contain a PipelineManager matching the supplied avatar ID.");
            return AvatarProfile.ForUpload(root, containerId);
        }
        if (root.Snapshots.ContainsKey("AvatarPacking"))
            throw new InvalidDataException("An anonymous check cannot reuse an assigned SDK packing report.");
        if (pipeline != null) root.RemoveSnapshot(pipeline);
        // The temporary ID belongs to the container only. An offline check
        // cannot assert that the SDK pipeline completed or set fallback status.
        root.AddSnapshot(new ObjectSnapshot("PipelineManager", "PipelineManager",
            [SnapshotField.Scalar("blueprintId", "string", "")], "VRC.Core", "VRCCore-Editor.dll"));
        return AvatarProfile.ForAnonymousCheck(root, containerId);
    }
}
