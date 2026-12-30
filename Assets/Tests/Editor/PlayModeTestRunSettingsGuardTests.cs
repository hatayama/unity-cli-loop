using System.IO;

using NUnit.Framework;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests that the settings a PlayMode test run changes for its own time stay out of the files of the project.
    /// </summary>
    public sealed class PlayModeTestRunSettingsGuardTests
    {
        private const string SettingsPath = "ProjectSettings/ProjectSettings.asset";

        private string _savedSettings;
        private bool _runInBackground;

        [SetUp]
        public void SetUp()
        {
            _savedSettings = File.ReadAllText(SettingsPath);
            _runInBackground = PlayerSettings.runInBackground;
        }

        [TearDown]
        public void TearDown()
        {
            PlayModeTestRunSettingsGuard.IsActive = false;
            PlayerSettings.runInBackground = _runInBackground;
            if (File.ReadAllText(SettingsPath) != _savedSettings)
            {
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// Verifies that Unity does not write a setting changed during a run when it saves all changed assets.
        /// </summary>
        [Test]
        public void SaveAssets_DuringARun_LeavesTheSettingsFileAlone()
        {
            PlayModeTestRunSettingsGuard.IsActive = true;
            PlayerSettings.runInBackground = !_runInBackground;

            AssetDatabase.SaveAssets();

            Assert.That(File.ReadAllText(SettingsPath), Is.EqualTo(_savedSettings));
        }

        /// <summary>
        /// Verifies that only the files with settings of the run are left out of a save, and only during a run.
        /// </summary>
        [TestCase(true, "Assets/Wallet.asset,ProjectSettings/TagManager.asset")]
        [TestCase(false, "Assets/Wallet.asset,ProjectSettings/EditorSettings.asset,ProjectSettings/ProjectSettings.asset,ProjectSettings/TagManager.asset")]
        public void OnWillSaveAssets_LeavesOutTheSettingsOfTheRun_OnlyDuringARun(bool isActive, string expected)
        {
            PlayModeTestRunSettingsGuard.IsActive = isActive;
            string[] paths =
            {
                "Assets/Wallet.asset",
                "ProjectSettings/EditorSettings.asset",
                SettingsPath,
                "ProjectSettings/TagManager.asset"
            };

            Assert.That(PlayModeTestRunSettingsGuard.OnWillSaveAssets(paths), Is.EqualTo(expected.Split(',')));
        }
    }
}
