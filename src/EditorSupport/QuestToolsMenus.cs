// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Menu = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;

namespace KRT.VRCQuestTools.Utils;

public static partial class VRCSDKUtility
{
    public static readonly System.Type[] UnsupportedComponentTypes = [
        typeof(Cloth),typeof(Camera),typeof(Light),typeof(VRC.SDKBase.VRC_SpatialAudioSource),
        typeof(AudioSource),typeof(Joint),typeof(Rigidbody),typeof(Collider),typeof(UnityEngine.Animations.IConstraint)];
    public static bool IsUnsupportedComponentType(System.Type type) => UnsupportedComponentTypes.Any(t=>t.IsAssignableFrom(type));

    static IEnumerable<Menu.Control> Controls(Menu root)
    {
        var visited = new HashSet<Menu>();
        var pending = new Stack<Menu>();
        if (root) pending.Push(root);
        while (pending.TryPop(out var menu))
        {
            if (!visited.Add(menu)) continue;
            foreach (var c in menu.controls)
            {
                yield return c;
                if (c.subMenu) pending.Push(c.subMenu);
            }
        }
    }

    public static Texture2D[] GetTexturesFromMenu(Menu root) =>
        Controls(root).Select(c=>c.icon).Where(t=>t).Distinct().ToArray();

    public static Menu DuplicateExpressionsMenu(Menu root)
    {
        var copies = new Dictionary<Menu,Menu>();
        Menu Copy(Menu menu)
        {
            if (copies.TryGetValue(menu,out var old)) return old;
            var copy = copies[menu] = Object.Instantiate(menu);
            foreach (var control in copy.controls)
                if (control.subMenu) control.subMenu = Copy(control.subMenu);
            return copy;
        }
        return Copy(root);
    }

    public static void ResizeExpressionMenuIcons(Menu root,int limit,bool compress,System.Func<Texture2D,Texture2D,Texture2D> finish)
    {
        var icons = new Dictionary<Texture2D,Texture2D>();
        foreach (var control in Controls(root))
        {
            var icon = control.icon;
            if (limit==0) { control.icon=null; continue; }
            if (!icon || (icon.width<=limit && icon.height<=limit && !(compress && TextureUtility.IsUncompressedFormat(icon.format)))) continue;
            if (!icons.TryGetValue(icon,out var replacement))
            {
                var rt = RenderTexture.GetTemporary(System.Math.Min(icon.width,limit),System.Math.Min(icon.height,limit));
                try
                {
                    Graphics.Blit(icon,rt);
                    replacement = TextureUtility.LoadUncompressedTexture(rt);
                    replacement.name = icon.name+" (VQT Resize)";
                    icons.Add(icon,replacement=finish(icon,replacement));
                }
                finally { RenderTexture.ReleaseTemporary(rt); }
            }
            control.icon = replacement;
        }
    }
}
