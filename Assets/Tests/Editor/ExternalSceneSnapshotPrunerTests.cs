using System;
using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests how Scene fingerprints recorded during Play Mode are dropped when Edit Mode returns.
    /// </summary>
    public sealed class ExternalSceneSnapshotPrunerTests
    {
        [Test]
        public void RemoveSnapshotsForScenesNotOpen_RemovesRuntimeLoadedScenesAndKeepsOpenOnes()
        {
            // Verifies fingerprints a compile during Play recorded for Scenes loaded only at runtime do not survive into Edit Mode.
            Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)> snapshots =
                new Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)>(StringComparer.Ordinal)
                {
                    ["Assets/Scenes/Bootstrap.unity"] = (true, DateTime.MinValue, 10),
                    ["Assets/Scenes/RuntimeOnly.unity"] = (true, DateTime.MinValue, 20)
                };

            string[] removed = ExternalSceneSnapshotPruner.RemoveSnapshotsForScenesNotOpen(
                snapshots,
                new[] { "Assets/Scenes/Bootstrap.unity" });

            Assert.That(removed, Is.EqualTo(new[] { "Assets/Scenes/RuntimeOnly.unity" }));
            Assert.That(snapshots.Keys, Is.EqualTo(new[] { "Assets/Scenes/Bootstrap.unity" }));
        }

        [Test]
        public void RemoveSnapshotsForScenesNotOpen_WhenAllOpen_RemovesNothing()
        {
            // Verifies the baseline for Scenes still open in the Editor is kept so external changes remain detectable.
            Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)> snapshots =
                new Dictionary<string, (bool Exists, DateTime LastWriteTimeUtc, long Length)>(StringComparer.Ordinal)
                {
                    ["Assets/Scenes/Bootstrap.unity"] = (true, DateTime.MinValue, 10)
                };

            string[] removed = ExternalSceneSnapshotPruner.RemoveSnapshotsForScenesNotOpen(
                snapshots,
                new[] { "Assets/Scenes/Bootstrap.unity" });

            Assert.That(removed, Is.Empty);
            Assert.That(snapshots.Count, Is.EqualTo(1));
        }
    }
}
