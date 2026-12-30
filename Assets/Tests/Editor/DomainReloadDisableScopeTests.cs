using System;
using System.IO;

using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies Enter Play Mode settings recovery for DomainReloadDisableScope.
    /// </summary>
    public sealed class DomainReloadDisableScopeTests
    {
        private static readonly string MarkerFilePath = DomainReloadDisableScopeRecovery.MarkerFilePathForTests;
        private static readonly string TempFilePath = DomainReloadDisableScopeRecovery.TempFilePathForTests;
        private const string StoredEnabledName = "m_EnterPlayModeOptionsEnabled";
        private const string StoredOptionsName = "m_EnterPlayModeOptions";

        private bool _originalStoredEnabled;
        private int _originalStoredOptions;
        private bool _markerFileExisted;
        private string _markerFileContent;
        private bool _tempFileExisted;
        private string _tempFileContent;

        [SetUp]
        public void SetUp()
        {
            (_originalStoredEnabled, _originalStoredOptions) = ReadStoredSettings();
            _markerFileExisted = File.Exists(MarkerFilePath);
            _markerFileContent = _markerFileExisted ? File.ReadAllText(MarkerFilePath) : string.Empty;
            _tempFileExisted = File.Exists(TempFilePath);
            _tempFileContent = _tempFileExisted ? File.ReadAllText(TempFilePath) : string.Empty;

            DomainReloadDisableScope.ResetActiveScopeCountForTests();
            DomainReloadDisableScopeRecovery.ClearPendingRestoreForTests();
        }

        [TearDown]
        public void TearDown()
        {
            StoreSettings(_originalStoredEnabled, _originalStoredOptions);
            DomainReloadDisableScope.ResetActiveScopeCountForTests();
            DomainReloadDisableScopeRecovery.ClearPendingRestoreForTests();
            RestoreFile(MarkerFilePath, _markerFileExisted, _markerFileContent);
            RestoreFile(TempFilePath, _tempFileExisted, _tempFileContent);
        }

        [Test]
        public void Dispose_RestoresOriginalSettingsAndDeletesMarkerFile()
        {
            // Verifies that a completed scope restores settings and removes its recovery marker.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);

            using (DomainReloadDisableScope scope = new DomainReloadDisableScope())
            {
                Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
                Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));
                Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);
            }

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
        }

        [TestCase(false, EnterPlayModeOptions.None)]
        [TestCase(false, EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload)]
        [TestCase(true, EnterPlayModeOptions.None)]
        [TestCase(true, EnterPlayModeOptions.DisableSceneReload)]
        public void Dispose_LeavesTheStoredSettingsAsTheyWere(bool enabled, EnterPlayModeOptions options)
        {
            // Verifies that a scope leaves nothing behind that the next save would write into the settings file.
            StoreSettings(enabled, (int)options);

            using (new DomainReloadDisableScope())
            {
                Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
                Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));
            }

            Assert.That(ReadStoredSettings(), Is.EqualTo((enabled, (int)options)));
        }

        [Test]
        public void Dispose_KeepsDomainReloadDisabled_UntilLastNestedScopeDisposes()
        {
            // Verifies that nested scopes restore settings only after the final scope exits.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);

            DomainReloadDisableScope outerScope = new DomainReloadDisableScope();
            DomainReloadDisableScope innerScope = new DomainReloadDisableScope();

            innerScope.Dispose();

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);

            outerScope.Dispose();

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
        }

        [Test]
        public void RestoreIfPending_RestoresOriginalSettings_WhenScopeWasAbandoned()
        {
            // Verifies that a marker left by an abandoned scope can restore the original settings.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);

            DomainReloadDisableScope scope = new DomainReloadDisableScope();
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));

            DomainReloadDisableScopeRecovery.RestoreIfPending();

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
            System.GC.KeepAlive(scope);
        }

        [Test]
        public void Constructor_RestoresStaleMarker_BeforeSavingNewRunMarker()
        {
            // Verifies that stale recovery state is consumed before the next run records its baseline.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);

            DomainReloadDisableScope abandonedScope = new DomainReloadDisableScope();
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);
            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();

            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(0));
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);

            DomainReloadDisableScope nextScope = new DomainReloadDisableScope();
            DomainReloadDisableScopeRecoveryData markerData = DomainReloadDisableScopeRecovery.ReadMarkerDataForTests();

            Assert.That(markerData.originalOptionsEnabled, Is.False);
            Assert.That(markerData.originalOptions, Is.EqualTo((int)EnterPlayModeOptions.None));

            nextScope.Dispose();

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
            System.GC.KeepAlive(abandonedScope);
        }

        [Test]
        public void RecoverAbandonedScopeBeforeNewRun_WhenCountIsPositiveWithoutMarker_ShouldClearPhantomCount()
        {
            // Verifies inconsistent abandoned counts cannot block the next run from saving a fresh marker.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);
            DomainReloadDisableScope abandonedScope = new DomainReloadDisableScope();
            DomainReloadDisableScopeRecovery.ClearPendingRestoreForTests();
            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(1));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);

            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();

            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(0));

            DomainReloadDisableScope nextScope = new DomainReloadDisableScope();
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);
            nextScope.Dispose();
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
            System.GC.KeepAlive(abandonedScope);
        }

        [Test]
        public void Dispose_AfterRecoverAbandonedScope_ShouldBeIdempotent()
        {
            // Verifies disposing a live instance after Recover no longer asserts or double-restores.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);
            DomainReloadDisableScope abandonedScope = new DomainReloadDisableScope();
            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();

            Assert.DoesNotThrow(() => abandonedScope.Dispose());
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(0));
        }

        [Test]
        public void Dispose_OfAbandonedInstance_AfterNewScopeStarted_ShouldLeaveNewScopeIntact()
        {
            // Verifies a delayed Dispose from an abandoned scope cannot restore settings under a newer scope.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);
            DomainReloadDisableScope abandonedScope = new DomainReloadDisableScope();
            int generationBeforeRecover = DomainReloadDisableScope.GetGenerationForTests();
            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();
            Assert.That(DomainReloadDisableScope.GetGenerationForTests(), Is.EqualTo(generationBeforeRecover + 1));

            DomainReloadDisableScope nextScope = new DomainReloadDisableScope();
            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(1));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));

            abandonedScope.Dispose();

            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(1));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));

            nextScope.Dispose();
            Assert.That(DomainReloadDisableScope.GetActiveScopeCountForTests(), Is.EqualTo(0));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
        }

        [Test]
        public void RecoverAbandonedScopeBeforeNewRun_WhenCountIsZeroWithPendingMarker_ShouldRestoreSettings()
        {
            // Verifies domain-reload-like state (count reset, marker retained) is cleared before a new run.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);
            DomainReloadDisableScope abandonedScope = new DomainReloadDisableScope();
            DomainReloadDisableScope.ResetActiveScopeCountForTests();
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.True);

            DomainReloadDisableScope.RecoverAbandonedScopeBeforeNewRun();

            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.False);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.None));
            Assert.That(DomainReloadDisableScopeRecovery.HasPendingRestoreForTests(), Is.False);
            System.GC.KeepAlive(abandonedScope);
        }

        [Test]
        public void RestoreIfPending_LeavesNoMarkerFile_AfterSuccessfulRestore()
        {
            // Verifies that successful recovery deletes the marker instead of saving a cleared state.
            SetEnterPlayModeSettings(false, EnterPlayModeOptions.None);
            DomainReloadDisableScope scope = new DomainReloadDisableScope();

            DomainReloadDisableScopeRecovery.RestoreIfPending();

            Assert.That(File.Exists(MarkerFilePath), Is.False);
            Assert.That(File.Exists(TempFilePath), Is.False);
            System.GC.KeepAlive(scope);
        }

        [Test]
        public void RestoreIfPending_RejectsUnsupportedEnterPlayModeOptionBits()
        {
            // Verifies that corrupted markers cannot write unsupported option bits into EditorSettings.
            SetEnterPlayModeSettings(true, EnterPlayModeOptions.DisableDomainReload);
            string json = "{ \"originalOptionsEnabled\": false, \"originalOptions\": 1024 }";
            File.WriteAllText(MarkerFilePath, json);

            InvalidOperationException exception =
                Assert.Throws<InvalidOperationException>(() => DomainReloadDisableScopeRecovery.RestoreIfPending());

            Assert.That(exception.Message, Does.Contain("supported Enter Play Mode option bits"));
            Assert.That(EditorSettings.enterPlayModeOptionsEnabled, Is.True);
            Assert.That(EditorSettings.enterPlayModeOptions, Is.EqualTo(EnterPlayModeOptions.DisableDomainReload));
            Assert.That(File.Exists(MarkerFilePath), Is.False);
        }

        [Test]
        public void SaveCurrentSettings_ThrowsAndKeepsExistingMarker_WhenMarkerAlreadyExists()
        {
            // Verifies that saving refuses to replace an unrecovered marker.
            string directoryPath = Path.GetDirectoryName(MarkerFilePath);
            if (!string.IsNullOrEmpty(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            string existingJson = "{ \"originalOptionsEnabled\": true, \"originalOptions\": 1 }";
            File.WriteAllText(MarkerFilePath, existingJson);

            LogAssert.Expect(LogType.Assert, "recovery marker must be restored before saving a new marker");
            InvalidOperationException exception =
                Assert.Throws<InvalidOperationException>(() => DomainReloadDisableScopeRecovery.SaveCurrentSettings());

            Assert.That(exception.Message, Does.Contain("must be restored before saving"));
            Assert.That(File.ReadAllText(MarkerFilePath), Is.EqualTo(existingJson));
            Assert.That(File.Exists(TempFilePath), Is.False);
        }

        // Why not the properties of EditorSettings: newer Unity versions store more than those tell or set back.
        private static (bool enabled, int options) ReadStoredSettings()
        {
            using SerializedObject stored = LoadStoredSettings();
            return (stored.FindProperty(StoredEnabledName).boolValue, stored.FindProperty(StoredOptionsName).intValue);
        }

        private static void StoreSettings(bool enabled, int options)
        {
            using SerializedObject stored = LoadStoredSettings();
            stored.FindProperty(StoredEnabledName).boolValue = enabled;
            stored.FindProperty(StoredOptionsName).intValue = options;
            stored.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedObject LoadStoredSettings()
        {
            return new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/EditorSettings.asset")[0]);
        }

        private static void SetEnterPlayModeSettings(bool enabled, EnterPlayModeOptions options)
        {
            EditorSettings.enterPlayModeOptionsEnabled = enabled;
            EditorSettings.enterPlayModeOptions = options;
        }

        private static void RestoreFile(string filePath, bool fileExisted, string fileContent)
        {
            if (!fileExisted)
            {
                return;
            }

            string directoryPath = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            File.WriteAllText(filePath, fileContent);
        }
    }
}
