using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which camera of the scene a --camera value means, and that the value given for a camera always leads back
    /// to that camera.
    /// </summary>
    public sealed class SceneCameraSelectorTests
    {
        /// <summary>
        /// Verifies a name that one camera has is enough to pick it, wherever it sits in the hierarchy.
        /// </summary>
        [TestCase("Main Camera", 0)]
        [TestCase("MinimapCamera", 1)]
        public void FindMatches_WithANameOfOneCamera_FindsIt(string value, int expected)
        {
            SceneCameraSelector selector = CreateSelector("Main Camera", "Rig/MinimapCamera");

            Assert.That(selector.FindMatches(value), Is.EqualTo(new[] { expected }));
        }

        /// <summary>
        /// Verifies a path from the scene root picks one of two cameras with the same name, with or without a leading slash.
        /// </summary>
        [TestCase("B/HudCamera")]
        [TestCase("/B/HudCamera")]
        public void FindMatches_WithAPath_FindsOnlyThatCamera(string value)
        {
            SceneCameraSelector selector = CreateSelector("A/HudCamera", "B/HudCamera", "World/B/HudCamera");

            Assert.That(selector.FindMatches(value), Is.EqualTo(new[] { 1 }));
        }

        /// <summary>
        /// Verifies a name that several cameras have finds all of them, so that the caller never gets one of them by chance.
        /// </summary>
        [Test]
        public void FindMatches_WithANameOfSeveralCameras_FindsAllInSceneOrder()
        {
            SceneCameraSelector selector = CreateSelector("Main Camera", "A/HudCamera", "B/HudCamera");

            Assert.That(selector.FindMatches("HudCamera"), Is.EqualTo(new[] { 1, 2 }));
        }

        /// <summary>
        /// Verifies a number after a name or a path picks that match, counted from 1.
        /// </summary>
        [TestCase("Main Camera#2", 2)]
        [TestCase("Rig/Eye#1", 1)]
        [TestCase("Rig/Eye#2", 3)]
        public void FindMatches_WithANumber_FindsThatMatch(string value, int expected)
        {
            SceneCameraSelector selector = CreateSelector("Main Camera", "Rig/Eye", "Main Camera", "Rig/Eye");

            Assert.That(selector.FindMatches(value), Is.EqualTo(new[] { expected }));
        }

        /// <summary>
        /// Verifies a value that names no camera finds nothing: another letter case, part of a name or a path, or a number
        /// that no match has.
        /// </summary>
        [TestCase("main camera")]
        [TestCase("Main")]
        [TestCase("Eye/Lens")]
        [TestCase("Main Camera#0")]
        [TestCase("Main Camera#2")]
        [TestCase("Main Camera#")]
        [TestCase("Main Camera#99999999999")]
        [TestCase("/Lens")]
        public void FindMatches_WithAValueOfNoCamera_FindsNothing(string value)
        {
            SceneCameraSelector selector = CreateSelector("Main Camera", "Rig/Eye/Lens");

            Assert.That(selector.FindMatches(value), Is.Empty);
        }

        /// <summary>
        /// Verifies the value given for a camera is its path, with a number only where the path is not enough.
        /// </summary>
        [TestCase("Main Camera|Rig/Eye", "Main Camera|Rig/Eye")]
        [TestCase("Main Camera|Main Camera", "Main Camera#1|Main Camera#2")]
        [TestCase("Main Camera|Rig/Main Camera", "/Main Camera|Rig/Main Camera")]
        [TestCase("Rig/Eye|Rig/Eye|Eye", "Rig/Eye#1|Rig/Eye#2|/Eye")]
        public void CreateValue_GivesThePathAndANumberOnlyWhereNeeded(string paths, string expected)
        {
            string[] cameras = paths.Split('|');
            SceneCameraSelector selector = CreateSelector(cameras);

            IEnumerable<string> values = cameras.Select((_, index) => selector.CreateValue(index));

            Assert.That(string.Join("|", values), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies the value given for each camera finds that camera alone, also where names look like a path, a number, or
        /// nothing at all.
        /// </summary>
        [TestCase("Main Camera|Main Camera|Rig/Main Camera|Rig/Main Camera")]
        [TestCase("Cam|Cam|Cam#1|Cam#2|Cam#02")]
        [TestCase("Cam|Cam#1|Rig/Cam|Rig/Cam#1|Rig/Cam")]
        [TestCase("Cam|/Cam|/Cam")]
        [TestCase("A/Cam|A/Cam|/A/Cam")]
        [TestCase("|Rig/|Cam ")]
        [TestCase("|Cam")]
        public void CreateValue_LeadsBackToTheSameCamera(string paths)
        {
            string[] cameras = paths.Split('|');
            SceneCameraSelector selector = CreateSelector(cameras);

            for (int index = 0; index < cameras.Length; index++)
            {
                string value = selector.CreateValue(index);

                Assert.That(selector.FindMatches(value), Is.EqualTo(new[] { index }), $"value '{value}' of '{cameras[index]}'");
                Assert.That(value, Is.Not.Empty);
            }
        }

        // The name is what follows the last slash, except for a path that starts with one: that slash belongs to the name of
        // a root object.
        private static SceneCameraSelector CreateSelector(params string[] paths)
        {
            return new SceneCameraSelector(paths
                .Select(path => new SceneCameraEntry(
                    path.StartsWith("/") ? path : path.Substring(path.LastIndexOf('/') + 1),
                    path,
                    "Level",
                    false))
                .ToArray());
        }
    }
}
