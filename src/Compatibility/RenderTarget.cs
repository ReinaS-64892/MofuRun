// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace UnityEngine;

public static class GL
{
    public static void Clear(bool clearDepth, bool clearColor, Color backgroundColor)
    {
        if (!clearColor) return;
        var target = RenderTexture.active ?? throw new InvalidOperationException("No render target");
        Array.Fill(target.pixels, target.Encode(backgroundColor));
    }
}
