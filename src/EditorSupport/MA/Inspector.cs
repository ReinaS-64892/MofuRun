// SPDX-License-Identifier: AGPL-3.0-or-later
using UnityEngine.UIElements;
using UnityEngine;

namespace nadena.dev.modular_avatar.core.editor
{
    // The inspector hosts a serialized property tree, with no GUI display or layout.
    public abstract class MAEditorBase : UnityEditor.Editor
    {
        protected virtual VisualElement CreateInnerInspectorGUI()=>null;
        public sealed override VisualElement CreateInspectorGUI()=>CreateInnerInspectorGUI();
        public sealed override void OnInspectorGUI()=>OnInnerInspectorGUI();
        protected abstract void OnInnerInspectorGUI();
        protected virtual void OnDestroy() { }
    }
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
