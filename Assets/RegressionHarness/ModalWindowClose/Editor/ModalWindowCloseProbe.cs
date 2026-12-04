using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.hatayama.UnityCliLoop.RegressionHarness
{
    // Opens dialogs that block the Editor's main thread, for scripts/regression-harness-modal-window-close.sh.
    public static class ModalWindowCloseProbe
    {
        public const string ButtonlessModalTitle = "uloop Harness Modal";
        public const string MessageBoxTitle = "uloop Harness Message Box";
        public const string NestedOuterModalTitle = "uloop Harness Outer Modal";
        public const string NestedInnerModalTitle = "uloop Harness Inner Modal";

        // Opens a modal EditorWindow whose buttons are UI Toolkit elements, which the OS cannot read,
        // and logs which way it closed once ShowModal returns.
        public static void OpenButtonlessModal()
        {
            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            // What closing the window without a button leaves, as in Package Manager's dialogs.
            string result = "Cancel";
            window.titleContent = new GUIContent(ButtonlessModalTitle);
            Button open = new Button(() => { result = "Default"; window.Close(); }) { text = "Open Something" };
            Button close = new Button(() => { result = "Close"; window.Close(); }) { text = "Close" };
            window.rootVisualElement.Add(new Label("Harness body text"));
            window.rootVisualElement.Add(open);
            window.rootVisualElement.Add(close);
            open.Focus();
            window.ShowModal();
            Debug.Log("[ModalWindowCloseProbe] modal result=" + result);
        }

        // Opens a modal Editor window that opens a second modal Editor window over itself, and logs
        // that the outer one closed once its ShowModal returns.
        public static void OpenNestedModals()
        {
            NestedOuterModalWindow outer = ScriptableObject.CreateInstance<NestedOuterModalWindow>();
            outer.titleContent = new GUIContent(NestedOuterModalTitle);
            outer.ShowModal();
            Debug.Log("[ModalWindowCloseProbe] nested outer closed");
        }

        // Opens a native message box whose buttons the OS can read.
        public static void OpenMessageBox()
        {
            bool ok = EditorUtility.DisplayDialog(MessageBoxTitle, "Harness body text", "OK", "Cancel");
            Debug.Log("[ModalWindowCloseProbe] message box result=" + ok);
        }
    }
}
