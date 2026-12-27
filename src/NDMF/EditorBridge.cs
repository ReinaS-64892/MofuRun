using System;
using UnityEngine.UIElements;

namespace nadena.dev.ndmf.ui
{
    internal static class ErrorReportWindow
    {
        public static void ShowErrorReportWindow(){}
        public static void ShowReport(ErrorReport report){}
    }
    internal sealed class SimpleErrorUI : VisualElement
    {
        internal SimpleErrorUI(ErrorReport report,SimpleError error){}
        internal void AddAutofix(Action fix){}
        internal void AddStackTrace(string text){}
    }
    internal static class GeneratedAssetBundleExtractor
    {
        internal static bool IsAssetTypeHidden(Type type)=>false;
    }
}

namespace nadena.dev.ndmf.ui
{
    internal static class Menus
    {
        internal const string ENABLE_PREVIEW_MENU_NAME="Tools/NDM Framework/Enable Previews";
        internal const int ENABLE_PREVIEW_PRIO=0;
    }
}
