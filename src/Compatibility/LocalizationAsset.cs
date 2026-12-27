// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace UnityEngine
{
    // NDMF, AAO and TTT ship singular gettext entries. Localizations are static
    // resources, independent of any avatar asset directory or active scene.
    public sealed class LocalizationAsset : Object
    {
        readonly Dictionary<string,string> entries=new(StringComparer.Ordinal);
        public string localeIsoCode {get;private set;}
        public string GetLocalizedString(string key)=>entries.GetValueOrDefault(key,key);

        internal LocalizationAsset(Stream input)
        {
            using var reader=new StreamReader(input);
            string key=null;
            var text=new StringBuilder();
            void Save()
            {
                if(key==null)return;
                if(key.Length==0)
                {
                    foreach(string line in text.ToString().Split('\n'))
                        if(line.StartsWith("Language:",StringComparison.Ordinal))localeIsoCode=line[9..].Trim();
                }
                else if(text.Length!=0)entries[key]=text.ToString();
                key=null;
            }
            while(reader.ReadLine() is {} line)
            {
                line=line.Trim();
                if(line.Length==0 || line.StartsWith('#'))continue;
                if(line.StartsWith("msgid",StringComparison.Ordinal))
                {
                    Save();
                    text.Clear();
                    line=line[5..].Trim();
                }
                else if(line.StartsWith("msgstr",StringComparison.Ordinal))
                {
                    key=text.ToString();
                    text.Clear();
                    line=line[6..].Trim();
                    // Both pinned TTT catalogs terminate a quoted msgstr with a semicolon.
                    if(line.EndsWith("\";",StringComparison.Ordinal))line=line[..^1];
                }
                if(line.Length==0)continue;
                if(line.Length<2 || !line.StartsWith('"') || !line.EndsWith('"'))
                    throw new InvalidDataException("Unsupported localization entry");
                text.Append(Regex.Unescape(line[1..^1]));
            }
            Save();
            if(string.IsNullOrEmpty(localeIsoCode))throw new InvalidDataException("Missing localization language");
        }
    }
}

namespace UnityEditor
{
    public static partial class EditorGUILayout {public static void Separator()=>throw new NotSupportedException("Editor UI");}
}
