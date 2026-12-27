// SPDX-License-Identifier: AGPL-3.0-or-later
namespace nadena.dev.ndmf.platform
{
    internal record Platform(string QualifiedName) : INDMFPlatformProvider
    {
        public string DisplayName => QualifiedName;
    }
}

namespace nadena.dev.ndmf
{
    public sealed partial class BuildContext
    {
        public T[] GetComponents<T>() => AvatarRootObject.GetComponentsInChildren<T>(true);
    }
}
