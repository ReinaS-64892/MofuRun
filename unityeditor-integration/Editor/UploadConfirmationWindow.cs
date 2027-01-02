// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using UnityEditor;
using UnityEngine;

namespace MofuRun.Unity.Editor
{
    internal sealed class UploadConfirmationWindow : EditorWindow
    {
        const string Warning =
            "<size=16>この機能は、非常に実験的な機能です。</size>\n\n" +
            "MofuRun/Unilacrum (その他 OSS シェーダーコンパイラー) によって生成した Assetbundle を VRCSDK を使用し VRChat に アップロード する機能です。\n\n" +
            "アップロードには、VRCSDK の [PublicAPI] が付与された、VRChat 公式の Public API のみを使用します。\n\n" +
            "ですが、 Unity Editor 以外から生成された AssetBundle をアップロードすることに対した明確な許可は、利用規約等に明文化されていない状況です。\n\n" +
            "VRCSDK/VRChat の利用規約に明確に保証された行為ではなく\n\n" +
            "<size=16>アカウントの BAN などの可能性を完全に否定することが出来ません。</size>\n\n" +
            "<size=16>ほんとうに 有効化 しますか？</size>\n\n";

        MofuRunWindow owner;
        Vector2 scroll;
        GUIStyle warningStyle;

        internal static void Open(MofuRunWindow owner)
        {
            var window = GetWindow<UploadConfirmationWindow>(true, "MofuRun Upload 機能の有効化", true);
            window.minSize = new Vector2(580, 380);
            window.owner = owner;
            window.scroll = Vector2.zero;
        }

        void OnGUI()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins))
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                warningStyle ??= new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true };
                EditorGUILayout.LabelField(Warning, warningStyle);
                EditorGUILayout.Space();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("キャンセル", GUILayout.Width(110)))
                    {
                        Close();
                        return;
                    }
                    if (GUILayout.Button("わたしはリスクを理解しているので有効化してください。"))
                    {
                        MofuRunSettings.UploadEnabled = true;
                        if (owner) owner.Repaint();
                        Close();
                    }
                }
                EditorGUILayout.Space();
            }
        }
    }
}
#endif
