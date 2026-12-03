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

        // Opens a native message box whose buttons the OS can read.
        public static void OpenMessageBox()
        {
            bool ok = EditorUtility.DisplayDialog(MessageBoxTitle, "Harness body text", "OK", "Cancel");
            Debug.Log("[ModalWindowCloseProbe] message box result=" + ok);
        }
    }
}
