// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.UIElements;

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
        public static IReadOnlyCollection<string> RegisteredLanguages=>registered;
        public static void RegisterLanguage(string code)=>registered.Add(code);
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,List<Action>> controls=new();
        public static void RegisterLanguageChangeCallback<T>(T owner,Action<T> callback) where T:class=>
            controls.GetOrCreateValue(owner).Add(()=>callback(owner));
        public static void ApplyFontPreferences(VisualElement element) {}
    }
}

namespace nadena.dev.ndmf.ui
{
    public sealed class LanguageSwitcher : VisualElement
    {
        public static void DrawImmediate()=>throw new NotSupportedException("Editor UI");
    }
}
