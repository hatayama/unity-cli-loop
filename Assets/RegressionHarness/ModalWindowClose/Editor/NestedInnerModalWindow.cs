using UnityEditor;
using UnityEngine.UIElements;

namespace io.github.hatayama.UnityCliLoop.RegressionHarness
{
    // The modal Editor window NestedOuterModalWindow opens over itself. It closes by itself after
    // 15 seconds, so that the harness never needs a person to clear it.
    public sealed class NestedInnerModalWindow : EditorWindow
    {
        private const long SelfCloseMilliseconds = 15000;
        private bool _closeScheduled;

        private void CreateGUI()
        {
            rootVisualElement.Add(new Label("Harness inner body text"));
            if (_closeScheduled)
            {
                return;
            }
            _closeScheduled = true;
            rootVisualElement.schedule.Execute(Close).StartingIn(SelfCloseMilliseconds);
        }
    }
}
