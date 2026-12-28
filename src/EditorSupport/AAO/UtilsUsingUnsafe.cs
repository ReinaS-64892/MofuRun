// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace Anatawa12.AvatarOptimizer
{
    internal static class UtilsUsingUnsafe
    {
        public static T EnumAllOne<T>() where T : struct,Enum => (T)Enum.ToObject(typeof(T),-1);
    }
}
