using System;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.Presentation
{
    /// <summary>
    /// Presents the switch that lets saved scripts go live by themselves in Play Mode.
    /// </summary>
    internal sealed class UnityCliLoopSettingsHotReloadPresenter
    {
        private readonly UnityCliLoopSettingsWindowUI _view;
        private readonly IUnityCliLoopEditorSettingsPort _editorSettingsPort;
        private readonly Func<bool> _isHotReloadToolEnabled;

        internal UnityCliLoopSettingsHotReloadPresenter(
            UnityCliLoopSettingsWindowUI view,
            IUnityCliLoopEditorSettingsPort editorSettingsPort,
            Func<bool> isHotReloadToolEnabled)
        {
            Debug.Assert(view != null, "view must not be null");
            Debug.Assert(editorSettingsPort != null, "editorSettingsPort must not be null");
            Debug.Assert(isHotReloadToolEnabled != null, "isHotReloadToolEnabled must not be null");

            _view = view ?? throw new ArgumentNullException(nameof(view));
            _editorSettingsPort = editorSettingsPort
                ?? throw new ArgumentNullException(nameof(editorSettingsPort));
            _isHotReloadToolEnabled = isHotReloadToolEnabled
                ?? throw new ArgumentNullException(nameof(isHotReloadToolEnabled));
        }

        internal void Refresh()
        {
            _view.UpdateHotReload(new HotReloadSectionData(
                _editorSettingsPort.GetSettings().hotReloadOnSave,
                _isHotReloadToolEnabled()));
        }

        internal void HandleHotReloadOnSaveChanged(bool isOn)
        {
            _editorSettingsPort.UpdateSettings(settings => settings with { hotReloadOnSave = isOn });
            Refresh();
        }
    }
}
