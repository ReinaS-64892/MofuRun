// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine.UIElements;

namespace nadena.dev.ndmf.ui
{
    // The CLI reads the actual ErrorReport from BuildContext. These UI entry
    // points never inspect or retain NDMF objects.
    internal static class ErrorReportWindow
    {
        public static void ShowErrorReportWindow(){}
        public static void ShowReport(object report){}
    }
    internal sealed class SimpleErrorUI : VisualElement
    {
        internal SimpleErrorUI(object report,object error){}
        internal void AddAutofix(Action fix){}
        internal void AddStackTrace(string text){}
    }
    internal static class GeneratedAssetBundleExtractor
    {
        internal static bool IsAssetTypeHidden(Type type)=>false;
    }
    internal static class Menus
    {
        internal const string ENABLE_PREVIEW_MENU_NAME="Tools/NDM Framework/Enable Previews";
        internal const int ENABLE_PREVIEW_PRIO=0;
    }
}
