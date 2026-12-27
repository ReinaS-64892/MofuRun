using System;
using System.IO;
using System.Linq;
using Unilacrum;
using UnityEngine;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        internal static Gradient ReadGradient(ComponentValue data)
        {
            // Color and opacity share key slots, but have independent timelines.
            var result = new Gradient
            {
                mode = (GradientMode)Number(data, "m_Mode"),
                linear = Number(data, "m_ColorSpace") == 1
            };
            if (!Enum.IsDefined(result.mode)) throw new InvalidDataException("Unknown gradient mode");
            Gradient.Key[] ReadKeys(string count, string prefix)
            {
                int length = (int)Number(data, count);
                if (length is < 0 or > 8) throw new InvalidDataException("Invalid gradient key count");
                if (length == 0) return [new(0, Color.white)];
                var keys = new Gradient.Key[length];
                for (int i=0; i<length; ++i)
                {
                    var c = data["key"+i];
                    keys[i] = new(Number(data, prefix+i) / 65535f,
                        new Color(Number(c,"r"), Number(c,"g"), Number(c,"b"), Number(c,"a",1)));
                }
                return keys.OrderBy(k => k.Time).ToArray();
            }
            result.colors = ReadKeys("m_NumColorKeys", "ctime");
            result.alphas = ReadKeys("m_NumAlphaKeys", "atime");
            return result;
        }
    }
}
