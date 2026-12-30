using UnityEngine;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Presentation
{
    /// <summary>
    /// Data structures for UnityCliLoopSettingsWindow View rendering
    /// Related classes: UnityCliLoopSettingsWindow, UnityCliLoopSettingsWindowUI
    /// </summary>
    
    public record ServerStatusData
    {
        public readonly bool IsRunning;
        public readonly string Status;
        public readonly Color StatusColor;

        public ServerStatusData(bool isRunning, string status, Color statusColor)
        {
            IsRunning = isRunning;
            Status = status;
            StatusColor = statusColor;
        }
    }
    
    public record ServerControlsData
    {
        public readonly bool IsServerRunning;

        public ServerControlsData(bool isServerRunning)
        {
            IsServerRunning = isServerRunning;
        }
    }
    
    public record HotReloadSectionData
    {
        public readonly bool IsOnSaveOn;
        public readonly bool IsToolEnabled;

        public HotReloadSectionData(bool isOnSaveOn, bool isToolEnabled)
        {
            IsOnSaveOn = isOnSaveOn;
            IsToolEnabled = isToolEnabled;
        }
    }

    public record ToolToggleItem
    {
        public readonly string ToolName;
        public readonly bool IsEnabled;
        public readonly bool IsThirdParty;
        public readonly string SkillDescription;

        public ToolToggleItem(
            string toolName,
            bool isEnabled,
            bool isThirdParty,
            string skillDescription)
        {
            ToolName = toolName;
            IsEnabled = isEnabled;
            IsThirdParty = isThirdParty;
            SkillDescription = skillDescription;
        }
    }

    public record ToolSettingsSectionData
    {
        public readonly bool ShowToolSettings;
        public readonly ToolToggleItem[] BuiltInTools;
        public readonly ToolToggleItem[] ThirdPartyTools;
        public readonly bool IsRegistryAvailable;
        public readonly bool HasToolListData;

        public ToolSettingsSectionData(
            bool showToolSettings,
            ToolToggleItem[] builtInTools,
            ToolToggleItem[] thirdPartyTools,
            bool isRegistryAvailable,
            bool hasToolListData = true)
        {
            ShowToolSettings = showToolSettings;
            BuiltInTools = builtInTools;
            ThirdPartyTools = thirdPartyTools;
            IsRegistryAvailable = isRegistryAvailable;
            HasToolListData = hasToolListData;
        }
    }

    public record CliSetupData
    {
        public readonly bool IsCliInstalled;
        public readonly string CliVersion;
        public readonly string RequiredCliVersion;
        public readonly string InstallTargetCliVersion;
        public readonly bool NeedsUpdate;
        public readonly bool CanUninstallCli;
        public readonly bool NeedsCliPathSetup;
        public readonly ManagedCliKind ManagedCliKind;
        public readonly bool IsInstallingCli;
        public readonly bool IsChecking;
        public readonly bool IsSkillStateChecking;
        public readonly bool IsClaudeSkillsInstalled;
        public readonly bool IsAgentsSkillsInstalled;
        public readonly bool IsCodexSkillsInstalled;
        public readonly bool IsAntigravitySkillsInstalled;
        public readonly SkillInstallState SelectedTargetInstallState;
        public readonly SkillsTarget SelectedTarget;
        public readonly bool GroupSkillsUnderUnityCliLoop;
        public readonly bool IsInstallingSkills;
        public readonly System.Collections.Generic.IReadOnlyList<SkillSetupTargetInfo> InstallableSkillTargets;
        public readonly SkillInstallRootSelection SkillInstallRootSelection;

        public CliSetupData(
            bool isCliInstalled,
            string cliVersion,
            string requiredCliVersion,
            string installTargetCliVersion,
            bool needsUpdate,
            bool canUninstallCli,
            bool needsCliPathSetup,
            ManagedCliKind managedCliKind,
            bool isInstallingCli,
            bool isChecking,
            bool isSkillStateChecking,
            bool isClaudeSkillsInstalled,
            bool isAgentsSkillsInstalled,
            bool isCodexSkillsInstalled,
            bool isAntigravitySkillsInstalled,
            SkillInstallState selectedTargetInstallState,
            SkillsTarget selectedTarget,
            bool groupSkillsUnderUnityCliLoop,
            bool isInstallingSkills,
            System.Collections.Generic.IReadOnlyList<SkillSetupTargetInfo> installableSkillTargets,
            SkillInstallRootSelection skillInstallRootSelection)
        {
            IsCliInstalled = isCliInstalled;
            CliVersion = cliVersion;
            RequiredCliVersion = requiredCliVersion;
            InstallTargetCliVersion = installTargetCliVersion;
            NeedsUpdate = needsUpdate;
            CanUninstallCli = canUninstallCli;
            NeedsCliPathSetup = needsCliPathSetup;
            ManagedCliKind = managedCliKind;
            IsInstallingCli = isInstallingCli;
            IsChecking = isChecking;
            IsSkillStateChecking = isSkillStateChecking;
            IsClaudeSkillsInstalled = isClaudeSkillsInstalled;
            IsAgentsSkillsInstalled = isAgentsSkillsInstalled;
            IsCodexSkillsInstalled = isCodexSkillsInstalled;
            IsAntigravitySkillsInstalled = isAntigravitySkillsInstalled;
            SelectedTargetInstallState = selectedTargetInstallState;
            SelectedTarget = selectedTarget;
            GroupSkillsUnderUnityCliLoop = groupSkillsUnderUnityCliLoop;
            IsInstallingSkills = isInstallingSkills;
            InstallableSkillTargets = installableSkillTargets;
            SkillInstallRootSelection = skillInstallRootSelection;
        }
    }

}
