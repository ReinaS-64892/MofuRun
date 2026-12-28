// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;

namespace lilToon;

// lilConstants reads the version metadata through two types in the inspector.
public static class lilToonInspector
{
    public sealed class lilToonVersion
    {
        public string version;
        public object semver;
    }
}

public static class lilDirectoryManager
{
    public static string GetPackageJsonPath() => Path.Combine(AppContext.BaseDirectory, "lilToon", "package.json");
}
