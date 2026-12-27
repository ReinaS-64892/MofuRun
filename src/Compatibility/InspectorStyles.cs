using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace UnityEngine
{
    public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
}
namespace UnityEngine.UIElements
{
    public partial class VisualElement
    {
        public ResolvedStyle resolvedStyle
        {
            get
            {
                var result = new ResolvedStyle { display = style.display.value };
                var sheets = new Stack<StyleSheet>();
                for (var e = this; e != null; e = e.parent)
                    foreach (var sheet in e.styleSheets) sheets.Push(sheet);
                foreach (var sheet in sheets) sheet?.Apply(this, result);
                return result;
            }
        }
    }
    public sealed class ResolvedStyle
    {
        public DisplayStyle display;
        public Color borderLeftColor;
        public float borderLeftWidth, opacity = 1;
        public FontStyle unityFontStyleAndWeight;
    }
    public sealed partial class StyleSheet
    {
        // Read the small subset of properties used to distinguish hidden,
        // inherited and overridden settings in the embedded inspector sheets.
        readonly List<(string[] Selector, string Property, string Value)> rules = new();
        internal static StyleSheet Read(string path, Stream file)
        {
            var sheet = new StyleSheet { name = path };
            using var reader = new StreamReader(file);
            foreach (var block in reader.ReadToEnd().Split('}'))
            {
                var parts = block.Split('{', 2);
                if (parts.Length != 2) continue;
                foreach (var selector in parts[0].Split(','))
                    foreach (var item in parts[1].Split(';'))
                    {
                        var field = item.Split(':', 2, StringSplitOptions.TrimEntries);
                        if (field.Length == 2 && field[0] is "display" or "opacity" or "border-left-width" or "border-left-color" or "-unity-font-style")
                            sheet.rules.Add((selector.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries), field[0], field[1]));
                    }
            }
            return sheet;
        }
        static bool Match(VisualElement e, string[] selector, int index)
        {
            if (index < 0 || e == null) return false;
            foreach (var part in selector[index].Split('.', StringSplitOptions.RemoveEmptyEntries))
                if (part.StartsWith('#') ? part[1..] != e.name : !e.ClassListContains(part)) return false;
            if (index == 0) return true;
            if (selector[index - 1] == ">") return Match(e.parent, selector, index - 2);
            for (var p = e.parent; p != null; p = p.parent) if (Match(p, selector, index - 1)) return true;
            return false;
        }
        internal void Apply(VisualElement element, ResolvedStyle style)
        {
            foreach (var (selector, key, value) in rules)
            {
                if (!Match(element, selector, selector.Length - 1)) continue;
                switch (key)
                {
                    case "display": style.display = value == "none" ? DisplayStyle.None : DisplayStyle.Flex; break;
                    case "opacity": style.opacity = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "-unity-font-style": style.unityFontStyleAndWeight = value == "bold" ? FontStyle.Bold : FontStyle.Normal; break;
                    case "border-left-width": style.borderLeftWidth = float.Parse(value.TrimEnd('p', 'x'), CultureInfo.InvariantCulture); break;
                    case "border-left-color":
                        if (value == "transparent") style.borderLeftColor = default;
                        else if (value.Length == 7 && value[0] == '#')
                        {
                            int rgb = int.Parse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                            style.borderLeftColor = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                        }
                        break;
                }
            }
        }
    }
}
