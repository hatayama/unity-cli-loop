using System.Linq;
using System.Threading;

using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies GameObject search over nested children, the tag filter, and the failure response for an
    /// invalid regular expression, on uniquely named temporary GameObjects.
    /// </summary>
    public sealed class FindGameObjectsUseCaseSearchTests
    {
        private const string RootName = "FindSearchFixtureRoot";
        private const string ChildName = "FindSearchFixtureChild";
        private const string GrandChildName = "FindSearchFixtureGrandChild";

        private GameObject _root;
        private FindGameObjectsUseCase _useCase;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject(RootName);
            GameObject child = new GameObject(ChildName);
            child.transform.SetParent(_root.transform);
            GameObject grandChild = new GameObject(GrandChildName);
            grandChild.transform.SetParent(child.transform);
            _useCase = new FindGameObjectsUseCase(new GameObjectFinderService(), new ComponentSerializer());
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        /// <summary>
        /// Verifies the search walks below the scene roots and returns every nested match with its path.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAContainsPattern_FindsNestedChildren()
        {
            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = "FindSearchFixture",
                SearchMode = SearchMode.contains
            });

            Assert.That(
                response.Results.Select(result => result.Name).ToArray(),
                Is.EquivalentTo(new[] { RootName, ChildName, GrandChildName }));
            Assert.That(
                response.Results.Single(result => result.Name == GrandChildName).Path,
                Is.EqualTo($"{RootName}/{ChildName}/{GrandChildName}"));
        }

        /// <summary>
        /// Verifies the selected mode does not claim an empty selection when the selected object is inactive.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithOnlyAnInactiveObjectSelected_SaysThatItIsInactive()
        {
            _root.SetActive(false);
            Object[] previousSelection = Selection.objects;
            Selection.objects = new Object[] { _root };
            try
            {
                FindGameObjectsResponse response = Execute(new FindGameObjectsSchema { SearchMode = SearchMode.selected });

                Assert.That(response.Results, Is.Empty);
                Assert.That(response.Message, Does.Contain("inactive"));
                Assert.That(response.Message, Does.Contain("--include-inactive"));
            }
            finally
            {
                Selection.objects = previousSelection;
            }
        }

        /// <summary>
        /// Verifies a tag filter drops an object whose tag differs, and keeps it when the tag matches.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithATagFilter_KeepsOnlyTheMatchingTag()
        {
            // Built-in tags keep the TagManager untouched; a tagged child gets past the Untagged shortcut.
            _root.transform.Find(ChildName).gameObject.tag = "EditorOnly";

            FindGameObjectsResponse mismatch = Execute(new FindGameObjectsSchema
            {
                NamePattern = ChildName,
                Tag = "MainCamera"
            });
            FindGameObjectsResponse match = Execute(new FindGameObjectsSchema
            {
                NamePattern = ChildName,
                Tag = "EditorOnly"
            });

            Assert.That(mismatch.Results.Where(result => result.Name == ChildName), Is.Empty);
            Assert.That(match.Results.Select(result => result.Name).ToArray(), Is.EqualTo(new[] { ChildName }));
        }

        /// <summary>
        /// Verifies a pattern that is not a regular expression is refused with the parser's reason and writes
        /// nothing to the Console.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnInvalidRegex_RefusesThePatternWithTheReason()
        {
            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = "(",
                SearchMode = SearchMode.regex
            });

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.TotalFound, Is.EqualTo(0));
            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorMessage, Does.StartWith("--name-pattern '(' is not a valid regular expression: "));
            Assert.That(response.ErrorMessage, Does.Contain("Not enough )"));
            Assert.That(response.ErrorMessage, Does.Contain("--search-mode contains"));
            LogAssert.NoUnexpectedReceived();
        }

        private FindGameObjectsResponse Execute(FindGameObjectsSchema parameters)
        {
            System.Threading.Tasks.Task<FindGameObjectsResponse> task = _useCase.ExecuteAsync(parameters, CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }
    }
}
