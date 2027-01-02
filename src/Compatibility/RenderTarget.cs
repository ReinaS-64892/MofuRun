// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace UnityEngine;

public static class GL
{
    [ThreadStatic] public static bool sRGBWrite;
    public static void Clear(bool clearDepth, bool clearColor, Color backgroundColor)
    {
        if (!clearColor) return;
        var target = RenderTexture.active ?? throw new InvalidOperationException("No render target");
        var pixel = target.Encode(backgroundColor);
        if (target.Pass is {} pass) pass.Clear(target, pixel);
        else Array.Fill(target.pixels, pixel);
    }
}
