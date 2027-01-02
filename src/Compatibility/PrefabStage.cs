// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace JetBrains.Annotations
{
    public sealed class UsedImplicitlyAttribute : Attribute { }
}

namespace UnityEditor
{
    public sealed class GenericMenu
    {
        public void AddDisabledItem(UnityEngine.GUIContent label)=>throw new NotSupportedException("Editor UI");
        public void AddItem(UnityEngine.GUIContent label,bool selected,Action callback)=>throw new NotSupportedException("Editor UI");
        public void AddItem(UnityEngine.GUIContent label,bool selected,Action<object> callback,object data)=>throw new NotSupportedException("Editor UI");
    }
    public static class L10n
    {
        public static string Tr(string text)=>text;
    }
}

namespace UnityEditor.SceneManagement
{
    public sealed class PrefabStage
    {
        public string assetPath {get;internal set;}
        public UnityEngine.SceneManagement.Scene scene {get;internal set;}
    }
    public static class PrefabStageUtility
    {
        public static PrefabStage GetPrefabStage(UnityEngine.GameObject obj)=>null;
        public static PrefabStage GetCurrentPrefabStage()=>null;
    }
}
