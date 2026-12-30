using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.hatayama.UnityCliLoop.Presentation
{
    /// <summary>
    /// UI section for the switch that lets saved scripts go live by themselves in Play Mode.
    /// </summary>
    public class HotReloadSection
    {
        // Why the other assets too: Unity cannot be told to leave only the scripts alone, so a changed
        // texture would otherwise seem to be ignored.
        private const string InfoText =
            "In Play Mode, saved C# edits go live in the running game without a compile. "
            + "Unity compiles them when Play Mode ends, and imports other changed assets then too.";

        // Why said: the switch would otherwise look on while nothing goes live.
        private const string ToolDisabledText = "Needs the hot-reload tool, which is disabled in Tool Settings.";

        private readonly Toggle _onSaveToggle;
        private readonly Label _infoLabel;

        public event Action<bool> OnHotReloadOnSaveChanged;

        public HotReloadSection(VisualElement root)
        {
            _onSaveToggle = root.Q<Toggle>("hot-reload-on-save-toggle");
            _infoLabel = root.Q<Label>("hot-reload-on-save-info");
            Debug.Assert(_onSaveToggle != null, "hot-reload-on-save-toggle must not be null");
            Debug.Assert(_infoLabel != null, "hot-reload-on-save-info must not be null");

            _onSaveToggle.RegisterValueChangedCallback(evt => OnHotReloadOnSaveChanged?.Invoke(evt.newValue));
        }

        public void Update(HotReloadSectionData data)
        {
            ViewDataBinder.UpdateToggle(_onSaveToggle, data.IsOnSaveOn);
            _onSaveToggle.SetEnabled(data.IsToolEnabled);
            _infoLabel.text = data.IsToolEnabled ? InfoText : ToolDisabledText;
        }
    }
}
