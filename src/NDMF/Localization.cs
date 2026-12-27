using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine.UIElements;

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

        internal static LocalizationAsset Load(string path)
        {
            const string folder="8b53df9f2e18428bbba2165c4f2af9be/";
            string name=path switch
            {
                "5cb11a9adc5d7404d8c01d558a5c0af6"=>"NDMF.en-US.po",
                "87c99a0330751d842a030f1385973541"=>"NDMF.ja-JP.po",
                "6916b2591b094f87a5d0fff8ae0b2186"=>"NDMF.zh-Hans.po",
                "b1fe4225ad3686e46bb3257770364b6e"=>"NDMF.zh-Hant.po",
                "42db3dbd5755c844984648836a49629f"=>"TTT.ja_JP.po",
                "b6008be0d5fa3d242ba93f9a930df3c3"=>"TTT.en_US.po",
                _ when path.StartsWith(folder,StringComparison.Ordinal)=>"AAO."+path[folder.Length..],
                _=>null
            };
            if(name==null)return null;
            using var stream=typeof(LocalizationAsset).Assembly.GetManifestResourceStream(name);
            return stream==null?null:new LocalizationAsset(stream);
        }
    }
}

namespace nadena.dev.ndmf.localization
{
    public static class LanguagePrefs
    {
        static string language=Environment.GetEnvironmentVariable("MOFURUN_LANGUAGE")??CultureInfo.CurrentUICulture.Name;
        static readonly HashSet<string> registered=new(StringComparer.OrdinalIgnoreCase);
        public static string Language
        {
            get=>language;
            set
            {
                if(language==value)return;
                language=value;
                foreach(var control in controls)foreach(var action in control.Value.ToArray())action();
            }
        }
        public static void RegisterLanguage(string code)=>registered.Add(code);
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,List<Action>> controls=new();
        public static void RegisterLanguageChangeCallback<T>(T owner,Action<T> callback) where T:class=>
            controls.GetOrCreateValue(owner).Add(()=>callback(owner));
        public static void ApplyFontPreferences(VisualElement element) {}
    }
}
namespace nadena.dev.ndmf.ui
{
    internal static class LanguageSwitcher
    {
        public static void DrawImmediate()=>throw new NotSupportedException("Editor UI");
    }
}
namespace nadena.dev.modular_avatar.core.editor
{
    internal class UIElementLocalizer : ndmf.localization.UIElementLocalizer
    {
        public UIElementLocalizer(ndmf.localization.Localizer localizer) : base(localizer) {}
    }
}
namespace UnityEditor
{
    public static partial class EditorGUILayout {public static void Separator()=>throw new NotSupportedException("Editor UI");}
}
