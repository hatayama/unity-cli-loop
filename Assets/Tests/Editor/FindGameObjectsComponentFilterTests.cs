using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which names --required-components accepts, and what it answers to a name that no component has.
    /// </summary>
    public sealed class FindGameObjectsComponentFilterTests
    {
        private const string HolderName = "FindComponentFixtureHolder";
        private const string NamesakeHolderName = "FindComponentFixtureNamesakeHolder";
        private const string InnerFullName = "io.github.hatayama.UnityCliLoop.Tests.Editor.RecordingTrackOuterFixture+Inner";

        private GameObject _holder;
        private GameObject _namesakeHolder;

        [SetUp]
        public void SetUp()
        {
            _holder = new GameObject(
                HolderName,
                typeof(Camera),
                typeof(PositionConstraint),
                typeof(RecordingTrackOuterFixture.Inner),
                typeof(TrackDuplicateA.RecordingTrackDuplicate));
            _namesakeHolder = new GameObject(NamesakeHolderName, typeof(TrackDuplicateB.RecordingTrackDuplicate));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_holder);
            Object.DestroyImmediate(_namesakeHolder);
        }

        /// <summary>
        /// Verifies an object is found by both names an answer shows for its component, also when the type is nested, by the
        /// name of a base class, and by a name only Unity's native side knows.
        /// </summary>
        [TestCase("Camera")]
        [TestCase("UnityEngine.Camera")]
        [TestCase("Inner")]
        [TestCase(InnerFullName)]
        [TestCase("Behaviour")]
        [TestCase("IConstraint")]
        public void ExecuteAsync_WithANameOfItsComponent_FindsTheObject(string componentName)
        {
            FindGameObjectsResponse response = Execute(componentName, SearchMode.exact);

            Assert.That(response.Results.Select(result => result.Name).ToArray(), Is.EqualTo(new[] { HolderName }));
        }

        /// <summary>
        /// Verifies the full name picks one of two component types that share a short name.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithTheFullNameOfANamesake_LeavesTheOtherTypeOut()
        {
            FindGameObjectsResponse response =
                Execute(typeof(TrackDuplicateB.RecordingTrackDuplicate).FullName, SearchMode.contains);

            Assert.That(response.Results.Select(result => result.Name).ToArray(), Is.EqualTo(new[] { NamesakeHolderName }));
        }

        /// <summary>
        /// Verifies a name that no component type has is refused, with the types that differ only in letter case or in what
        /// stands before the last name, and that nothing is written to the Console: an answer without results would look as
        /// if no object had the component.
        /// </summary>
        [TestCase("NoSuchComponent", SearchMode.exact, "")]
        [TestCase("camera", SearchMode.exact, " Did you mean UnityEngine.Camera?")]
        [TestCase("camera", SearchMode.path, " Did you mean UnityEngine.Camera?")]
        [TestCase("UnityEngine.Rendering.Camera", SearchMode.exact, " Did you mean UnityEngine.Camera?")]
        [TestCase("RecordingTrackOuterFixture.Inner", SearchMode.exact, " Did you mean " + InnerFullName + "?")]
        public void ExecuteAsync_WithANameNoComponentTypeHas_RefusesIt(string componentName, SearchMode searchMode, string hint)
        {
            FindGameObjectsResponse response = Execute(componentName, searchMode);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Results, Is.Empty);
            Assert.That(
                response.ErrorMessage,
                Is.EqualTo($"--required-components '{componentName}' is not a compiled component type of this project.{hint}"));
            LogAssert.NoUnexpectedReceived();
        }

        private static FindGameObjectsResponse Execute(string componentName, SearchMode searchMode)
        {
            FindGameObjectsUseCase useCase = new(new GameObjectFinderService(), new ComponentSerializer());
            Task<FindGameObjectsResponse> task = useCase.ExecuteAsync(
                new FindGameObjectsSchema
                {
                    NamePattern = searchMode == SearchMode.contains ? "FindComponentFixture" : HolderName,
                    SearchMode = searchMode,
                    RequiredComponents = new[] { componentName }
                },
                CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }
    }
}
