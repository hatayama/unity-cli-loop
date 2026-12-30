namespace io.github.hatayama.UnityCliLoop.Domain
{
    public record UnityCliLoopEditorSettingsData
    {
        public bool showDeveloperTools { get; init; } = false;
        public string lastSeenSetupWizardVersion { get; init; } = "";
        public string lastSeenSetupWizardMinimumDispatcherVersion { get; init; } = "";
        public bool suppressSetupWizardAutoShow { get; init; } = false;
        public bool legacySetupWizardStateMigrated { get; init; } = false;
        public bool showUnityCliLoopSecuritySetting { get; init; } = true;
        public bool showToolSettings { get; init; } = true;
        public bool installSkillsFlat { get; init; } = true;

        /// <summary>
        /// Whether hot reload brings saved scripts live by itself in Play Mode.
        /// </summary>
        public bool hotReloadOnSave { get; init; } = false;
    }
}
