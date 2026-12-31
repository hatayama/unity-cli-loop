using System;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Presentation
{
    /// <summary>
    /// View layer for UnityCliLoopSettingsWindow in MVP architecture.
    /// Owns UI sections and forwards user interactions to presenter via events.
    /// Related: UnityCliLoopSettingsWindow (presenter), UnityCliLoopSettingsModel (model)
    /// </summary>
    public class UnityCliLoopSettingsWindowUI : IDisposable
    {
        private const string GITHUB_ICON_RELATIVE_PATH = "Editor/Presentation/Setup/GitHub_Invertocat_White.png";

        private readonly VisualElement _root;

        private CliSetupSection _cliSetupSection;
        private ToolSettingsSection _toolSettingsSection;

        private Foldout _configurationFoldout;
        private ScrollView _mainScrollView;
        private VisualElement _githubLinkRow;
        private Label _githubLinkLabel;
        private Image _githubLinkIcon;

        public event Action OnRefreshCliVersion;
        public event Action OnInstallCli;
        public event Action OnInstallSkills;
        public event Action OnInstallAllSkills;
        public event Action OnRefreshSkillsState;
        public event Action<SkillsTarget> OnSkillsTargetChanged;
        public event Action<bool> OnGroupSkillsChanged;
        public event Action<SkillInstallRoot> OnSkillsInstallRootChanged;
        public event Action<bool> OnConfigurationFoldoutChanged;
        public event Action<bool> OnToolSettingsFoldoutChanged;
        public event Action<string, bool> OnToolToggled;

        public UnityCliLoopSettingsWindowUI(VisualElement root)
        {
            _root = root;
            LoadLayout();
            ApplyDebugStyle();
            InitializeSections();
        }

        private void ApplyDebugStyle()
        {
#if ULOOP_DEBUG
            VisualElement mainContainer = _root.Q<VisualElement>("main-scroll-view");
            mainContainer?.AddToClassList("unity-cli-loop-main-container--debug");
#endif
        }

        private void LoadLayout()
        {
            EditorWindowLayout.AddTo(_root, EditorWindowLayoutFile.Settings);

            VisualElement skillsPanelPlaceholder = _root.Q<VisualElement>("skills-setup-panel-placeholder");
            Debug.Assert(skillsPanelPlaceholder != null, "skills-setup-panel-placeholder must not be null");
            EditorWindowLayout.AddPartTo(_root, skillsPanelPlaceholder, EditorWindowLayoutFile.Skills);
        }

        private void InitializeSections()
        {
            _configurationFoldout = _root.Q<Foldout>("configuration-foldout");
            Debug.Assert(_configurationFoldout != null, "configuration-foldout must not be null");
            _configurationFoldout.RegisterValueChangedCallback(evt => OnConfigurationFoldoutChanged?.Invoke(evt.newValue));

            _cliSetupSection = new CliSetupSection(_root);
            _cliSetupSection.SetupBindings();
            _cliSetupSection.OnRefreshCliVersion += () => OnRefreshCliVersion?.Invoke();
            _cliSetupSection.OnInstallCli += () => OnInstallCli?.Invoke();
            _cliSetupSection.OnInstallSkills += () => OnInstallSkills?.Invoke();
            _cliSetupSection.OnInstallAllSkills += () => OnInstallAllSkills?.Invoke();
            _cliSetupSection.OnRefreshSkillsState += () => OnRefreshSkillsState?.Invoke();
            _cliSetupSection.OnSkillsTargetChanged += value => OnSkillsTargetChanged?.Invoke(value);
            _cliSetupSection.OnGroupSkillsChanged += value => OnGroupSkillsChanged?.Invoke(value);
            _cliSetupSection.OnSkillsInstallRootChanged += value => OnSkillsInstallRootChanged?.Invoke(value);

            _mainScrollView = _root.Q<ScrollView>("main-scroll-view");
            ConfigureScrollView();

            _toolSettingsSection = new ToolSettingsSection(_root);
            _toolSettingsSection.OnFoldoutChanged += value => OnToolSettingsFoldoutChanged?.Invoke(value);
            _toolSettingsSection.OnToolToggled += (toolName, enabled) => OnToolToggled?.Invoke(toolName, enabled);

            _githubLinkRow = _root.Q<VisualElement>("github-link-row");
            _githubLinkLabel = _root.Q<Label>("github-link-label");
            _githubLinkIcon = _root.Q<Image>("github-link-icon");
            Debug.Assert(_githubLinkRow != null, "github-link-row must not be null");
            Debug.Assert(_githubLinkLabel != null, "github-link-label must not be null");
            Debug.Assert(_githubLinkIcon != null, "github-link-icon must not be null");
            _githubLinkRow.RegisterCallback<ClickEvent>(_ => HandleOpenGitHub());
            _githubLinkRow.RegisterCallback<MouseEnterEvent>(_ => HandleGitHubHoverChanged(true));
            _githubLinkRow.RegisterCallback<MouseLeaveEvent>(_ => HandleGitHubHoverChanged(false));
            InitializeGitHubIcon();
        }

        private void ConfigureScrollView()
        {
            Debug.Assert(_mainScrollView != null, "mainScrollView must not be null");
            _mainScrollView.verticalScrollerVisibility = ScrollerVisibility.Auto;
            _mainScrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        private void InitializeGitHubIcon()
        {
            string iconPath = $"{UnityCliLoopConstants.PackageAssetPath}/{GITHUB_ICON_RELATIVE_PATH}";
            Texture2D iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
            Debug.Assert(iconTexture != null, $"GitHub icon not found at {iconPath}");
            _githubLinkIcon.image = iconTexture;
        }

        private static void HandleOpenGitHub()
        {
            UnityEngine.Application.OpenURL(UnityCliLoopUIConstants.PROJECT_REPOSITORY_URL);
        }

        private void HandleGitHubHoverChanged(bool isHovered)
        {
            ViewDataBinder.ToggleClass(_githubLinkRow, "unity-cli-loop-github-link--hover", isHovered);
            ViewDataBinder.ToggleClass(_githubLinkLabel, "unity-cli-loop-github-link__label--hover", isHovered);
            ViewDataBinder.ToggleClass(_githubLinkIcon, "unity-cli-loop-github-link__icon--hover", isHovered);
        }

        public void UpdateToolSettings(ToolSettingsSectionData data)
        {
            _toolSettingsSection?.Update(data);
        }

        public void UpdateSingleToolToggle(string toolName, bool enabled)
        {
            _toolSettingsSection?.UpdateSingleToggle(toolName, enabled);
        }

        public void UpdateConfigurationFoldout(bool show)
        {
            _configurationFoldout?.SetValueWithoutNotify(show);
        }

        public void UpdateCliSetup(CliSetupData data)
        {
            _cliSetupSection?.Update(data);
        }

        public void ShowCliInstallProgress()
        {
            _cliSetupSection?.ShowInstallProgress();
        }

        public void ReportCliInstallProgressLine(string line)
        {
            _cliSetupSection?.ReportInstallProgressLine(line);
        }

        public void HideCliInstallProgress()
        {
            _cliSetupSection?.HideInstallProgress();
        }

        public void Dispose()
        {
            _cliSetupSection = null;
            _toolSettingsSection = null;
            _configurationFoldout = null;
        }
    }
}
