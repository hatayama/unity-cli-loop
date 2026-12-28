using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Test fixture that verifies what a failed command without --undoable tells about the scene it left.
    /// </summary>
    [TestFixture]
    public class SceneLeftoversTests
    {
        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// What: a failed command names the first root objects it added, counts the rest, and points to the option.
        /// </summary>
        [Test]
        public void End_WhenAFailedCommandAddedRootObjects_NamesThemAndTheOption()
        {
            new GameObject("Old");
            using SceneLeftovers leftovers = SceneLeftovers.Begin();
            CreateObjects("Enemy0", "Enemy1", "Enemy2", "Enemy3", "Enemy4");

            string message = leftovers.End(CommandOutcome.Failed);

            Assert.That(message, Is.EqualTo(
                "The failed run left 5 new root objects in the open scenes (Enemy0, Enemy1, Enemy2 and 2 more). "
                + "With --undoable, the open scenes go back when a run fails."));
        }

        /// <summary>
        /// What: a failed command that destroyed a root object says so.
        /// </summary>
        [Test]
        public void End_WhenAFailedCommandDestroyedARootObject_CountsIt()
        {
            GameObject old = new("Old");
            using SceneLeftovers leftovers = SceneLeftovers.Begin();
            Object.DestroyImmediate(old);

            string message = leftovers.End(CommandOutcome.Failed);

            Assert.That(message, Does.StartWith("The failed run destroyed 1 root object. "));
        }

        /// <summary>
        /// What: nothing is said about a successful command, or a failed one that left the root objects as they were.
        /// </summary>
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void End_WhenThereIsNothingToWarnAbout_ReturnsNull(bool succeeded, bool addsAnObject)
        {
            new GameObject("Old");
            using SceneLeftovers leftovers = SceneLeftovers.Begin();
            if (addsAnObject)
            {
                CreateObjects("Enemy0");
            }

            string message = leftovers.End(succeeded ? CommandOutcome.Succeeded : CommandOutcome.Failed);

            Assert.That(message, Is.Null);
        }

        /// <summary>
        /// What: a command that opened another scene is not blamed for the objects of that scene.
        /// </summary>
        [Test]
        public void End_WhenAFailedCommandReplacedTheScene_ReturnsNull()
        {
            new GameObject("Old");
            using SceneLeftovers leftovers = SceneLeftovers.Begin();
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Assert.That(leftovers.End(CommandOutcome.Failed), Is.Null);
        }

        private static void CreateObjects(params string[] names)
        {
            foreach (string name in names)
            {
                new GameObject(name);
            }
        }
    }
}
