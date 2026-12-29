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
            FindGameObjectsResponse response = Search(SearchMode.exact, componentName);

            Assert.That(GetNames(response), Is.EqualTo(new[] { HolderName }));
        }

        /// <summary>
        /// Verifies the full name picks one of two component types that share a short name, and the short name finds both.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithTwoComponentTypesOfOneName_TellsThemApartByTheFullName()
        {
            FindGameObjectsResponse byFullName =
                Search(SearchMode.contains, typeof(TrackDuplicateB.RecordingTrackDuplicate).FullName);
            FindGameObjectsResponse byShortName =
                Search(SearchMode.contains, nameof(TrackDuplicateB.RecordingTrackDuplicate));

            Assert.That(GetNames(byFullName), Is.EqualTo(new[] { NamesakeHolderName }));
            Assert.That(GetNames(byShortName), Is.EquivalentTo(new[] { HolderName, NamesakeHolderName }));
        }

        /// <summary>
        /// Verifies a component type that the object does not have is a search without a match, not an error.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithATypeTheObjectDoesNotHave_FindsNothing()
        {
            FindGameObjectsResponse response = Search(SearchMode.exact, nameof(WindZone));

            Assert.That(response.Success, Is.True);
            Assert.That(response.Results, Is.Empty);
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
            FindGameObjectsResponse response = Search(searchMode, componentName);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Results, Is.Empty);
            Assert.That(
                response.ErrorMessage,
                Is.EqualTo($"--required-components '{componentName}' is not a compiled component type of this project.{hint}"));
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies a name without a compiled type is not called unknown while an object has such a component: the unknown
        /// one of two names is reported, and an object that another filter holds back keeps its explanation.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithANameOnlyUnityKnows_DoesNotCallItUnknown()
        {
            FindGameObjectsResponse withAnUnknownName = Search(SearchMode.exact, "IConstraint", "NoSuchComponent");
            _holder.SetActive(false);
            FindGameObjectsResponse heldBack = Search(SearchMode.path, "IConstraint");

            Assert.That(withAnUnknownName.ErrorMessage, Does.StartWith("--required-components 'NoSuchComponent' "));
            Assert.That(heldBack.Success, Is.True);
            Assert.That(heldBack.Message, Does.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies an empty component name is no search criterion: every object would look like a match.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithOnlyAnEmptyName_AsksForACriterion()
        {
            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema { RequiredComponents = new[] { "" } });

            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorMessage, Does.StartWith("At least one search criterion must be provided"));
        }

        private static string[] GetNames(FindGameObjectsResponse response)
        {
            return response.Results.Select(result => result.Name).ToArray();
        }

        private static FindGameObjectsResponse Search(SearchMode searchMode, params string[] componentNames)
        {
            return Execute(new FindGameObjectsSchema
            {
                NamePattern = searchMode == SearchMode.contains ? "FindComponentFixture" : HolderName,
                SearchMode = searchMode,
                RequiredComponents = componentNames
            });
        }

        private static FindGameObjectsResponse Execute(FindGameObjectsSchema parameters)
        {
            FindGameObjectsUseCase useCase = new(new GameObjectFinderService(), new ComponentSerializer());
            Task<FindGameObjectsResponse> task = useCase.ExecuteAsync(parameters, CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }
    }
}
