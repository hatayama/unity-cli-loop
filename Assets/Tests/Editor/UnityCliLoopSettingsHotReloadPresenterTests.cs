using System;

using NUnit.Framework;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.Presentation;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the switch of reload on save in the settings window, against the real settings view
    /// over a bare root.
    /// </summary>
    public sealed class UnityCliLoopSettingsHotReloadPresenterTests
    {
        private VisualElement _root;
        private UnityCliLoopSettingsWindowUI _view;
        private InMemoryEditorSettingsPort _settingsPort;
        private bool _isToolEnabled;
        private UnityCliLoopSettingsHotReloadPresenter _presenter;

        private Toggle OnSaveToggle => _root.Q<Toggle>("hot-reload-on-save-toggle");

        private Label Info => _root.Q<Label>("hot-reload-on-save-info");

        [SetUp]
        public void SetUp()
        {
            _root = new VisualElement();
            _view = new UnityCliLoopSettingsWindowUI(_root);
            _settingsPort = new InMemoryEditorSettingsPort();
            _isToolEnabled = true;
            _presenter = new UnityCliLoopSettingsHotReloadPresenter(_view, _settingsPort, () => _isToolEnabled);
        }

        [TearDown]
        public void TearDown()
        {
            _view.Dispose();
        }

        /// <summary>
        /// Verifies the box follows a switch that was made elsewhere, as an agent does with the command.
        /// </summary>
        [Test]
        public void Refresh_AfterTheModeWasSwitchedElsewhere_ShowsWhereItStands()
        {
            _presenter.Refresh();
            bool before = OnSaveToggle.value;
            _settingsPort.UpdateSettings(settings => settings with { hotReloadOnSave = true });

            _presenter.Refresh();

            Assert.That(before, Is.False);
            Assert.That(OnSaveToggle.value, Is.True);
        }

        /// <summary>
        /// Verifies a click on the box is stored without touching the other settings of the project.
        /// </summary>
        [Test]
        public void HandleHotReloadOnSaveChanged_StoresTheSwitchOnly()
        {
            _settingsPort.UpdateSettings(settings => settings with { showToolSettings = false });

            _presenter.HandleHotReloadOnSaveChanged(true);
            UnityCliLoopEditorSettingsData switchedOn = _settingsPort.GetSettings();
            _presenter.HandleHotReloadOnSaveChanged(false);

            Assert.That(switchedOn, Is.EqualTo(
                new UnityCliLoopEditorSettingsData { showToolSettings = false, hotReloadOnSave = true }));
            Assert.That(_settingsPort.GetSettings().hotReloadOnSave, Is.False);
        }

        /// <summary>
        /// Verifies the box cannot be used while the hot-reload tool is disabled, and says why, because no
        /// saved script would go live.
        /// </summary>
        [Test]
        public void Refresh_WhileTheToolIsDisabled_LocksTheBoxAndSaysWhy()
        {
            _presenter.Refresh();
            bool wasUsable = OnSaveToggle.enabledSelf;
            string usualText = Info.text;
            _isToolEnabled = false;

            _presenter.Refresh();

            Assert.That(wasUsable, Is.True);
            Assert.That(usualText, Does.Contain("Play Mode"));
            Assert.That(OnSaveToggle.enabledSelf, Is.False);
            Assert.That(Info.text, Does.Contain("hot-reload").And.Contain("disabled"));
        }

        private sealed class InMemoryEditorSettingsPort : IUnityCliLoopEditorSettingsPort
        {
            private UnityCliLoopEditorSettingsData _settings = new UnityCliLoopEditorSettingsData();

            public UnityCliLoopEditorSettingsData GetSettings()
            {
                return _settings;
            }

            public void SaveSettings(UnityCliLoopEditorSettingsData settings)
            {
                _settings = settings;
            }

            public void UpdateSettings(Func<UnityCliLoopEditorSettingsData, UnityCliLoopEditorSettingsData> transform)
            {
                _settings = transform(_settings);
            }

            public void RecoverSettingsFileIfNeeded()
            {
                throw new NotSupportedException();
            }

            public string GetLastSeenSetupWizardVersion()
            {
                throw new NotSupportedException();
            }

            public bool GetSuppressSetupWizardAutoShow()
            {
                throw new NotSupportedException();
            }

            public void SetSuppressSetupWizardAutoShow(bool suppressAutoShow)
            {
                throw new NotSupportedException();
            }

            public void SetShowToolSettings(bool showToolSettings)
            {
                throw new NotSupportedException();
            }

            public void SetInstallSkillsFlat(bool installSkillsFlat)
            {
                throw new NotSupportedException();
            }
        }
    }
}
