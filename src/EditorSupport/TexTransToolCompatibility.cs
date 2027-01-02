// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace GokouKotori.FBXUVTextureTransfer.Editor.NDMF;

// The Unity package probes PackageManager and a Unity-only assembly name.
// The CLI pins the package and supplies the backend visible to external layers.
public readonly record struct TexTransToolCompatibilityStatus(string Version, bool IsUnityBackend);

public static class TexTransToolCompatibility
{
    public const string MinimumVersion = "1.1.0-beta.9";
    internal static Func<TexTransToolCompatibilityStatus> Query;
    public static bool TryGetStatus(out TexTransToolCompatibilityStatus status,out string failure)
    {
        status = Query?.Invoke() ?? default;
        failure = status.Version == null ? "TexTransTool package metadata unavailable." : null;
        return failure == null;
    }

    public static bool TryIsVersionAtLeastMinimum(string version,out bool supported,out string failure)
    {
        // Only the pinned package is qualified for this adapter.
        supported = version == MinimumVersion;
        failure = supported ? null : $"Unverified TexTransTool version {version}.";
        return supported;
    }
}
