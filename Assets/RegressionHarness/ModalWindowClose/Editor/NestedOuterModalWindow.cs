using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.hatayama.UnityCliLoop.RegressionHarness
{
    // A modal Editor window that, half a second after it opens, opens another modal Editor window
    // over itself, for the nested case of scripts/regression-harness-modal-window-close.sh.
    public sealed class NestedOuterModalWindow : EditorWindow
    {
        private bool _innerScheduled;

        // Why the inner window is opened from a scheduled UI Toolkit callback: calling ShowModal from
        // IMGUI's OnGUI is cancelled by Unity, which refuses a modal loop while it draws.
        private void CreateGUI()
        {
            rootVisualElement.Add(new Label("Harness outer body text"));
            if (_innerScheduled)
            {
                return;
            }
            _innerScheduled = true;
            rootVisualElement.schedule.Execute(OpenInner).StartingIn(500);
        }

        private static void OpenInner()
        {
            NestedInnerModalWindow inner = CreateInstance<NestedInnerModalWindow>();
            inner.titleContent = new GUIContent(ModalWindowCloseProbe.NestedInnerModalTitle);
            inner.ShowModal();
            Debug.Log("[ModalWindowCloseProbe] nested inner closed");
        }
    }
}
