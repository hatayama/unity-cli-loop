using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies GameObject search over nested children, the selection, the tag and layer filters, what an answer says about
    /// things it leaves out, and the failure response for options that cannot be searched with, on uniquely named temporary
    /// GameObjects.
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

            FindGameObjectsResponse response = ExecuteWithSelection(includeInactive: false, _root);

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("inactive"));
            Assert.That(response.Message, Does.Contain("1 of 1 selected GameObjects"));
            Assert.That(response.Message, Does.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies the selected mode says how many of the selected objects it left out as inactive: without a word, the
        /// answer would look like the whole selection.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnInactiveObjectAmongTheSelected_SaysThatItIsLeftOut()
        {
            GameObject inactive = SwitchOffGrandChild();

            FindGameObjectsResponse response = ExecuteWithSelection(includeInactive: false, _root, inactive);

            Assert.That(response.Results.Single().Name, Is.EqualTo(RootName));
            Assert.That(response.Message, Does.Contain("1 of 2 selected GameObjects"));
            Assert.That(response.Message, Does.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies the same count stands next to the file that several selected objects are written to.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnInactiveObjectAmongSeveralSelected_SaysSoNextToTheFile()
        {
            GameObject inactive = SwitchOffGrandChild();

            FindGameObjectsResponse response =
                ExecuteWithSelection(includeInactive: false, _root, _root.transform.Find(ChildName).gameObject, inactive);
            File.Delete(response.ResultsFilePath);

            Assert.That(response.TotalFound, Is.EqualTo(2));
            Assert.That(response.Message, Does.StartWith("2 selected GameObjects exported to file."));
            Assert.That(response.Message, Does.Contain("1 of 3 selected GameObjects"));
        }

        /// <summary>
        /// Verifies an inactive selected object is not reported as one that could not be read.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnUnreadableAndAnInactiveObjectSelected_TellsThemApart()
        {
            GameObject inactive = SwitchOffGrandChild();
            _useCase = new FindGameObjectsUseCase(
                new GameObjectFinderService(),
                new FindGameObjectsPathAndLimitTests.ThrowingComponentSerializer());
            LogAssert.Expect(LogType.Warning, new Regex(RootName));

            FindGameObjectsResponse response = ExecuteWithSelection(includeInactive: false, _root, inactive);

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ProcessingErrors.Single().GameObjectName, Is.EqualTo(RootName));
            Assert.That(response.Message, Does.StartWith("No selected GameObject could be read"));
            Assert.That(response.Message, Does.Contain("1 of 2 selected GameObjects"));
        }

        /// <summary>
        /// Verifies there is no word about inactive objects when the answer holds all that is selected.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ExecuteAsync_WithTheWholeSelectionInTheAnswer_HasNoMessage(bool inactive)
        {
            _root.SetActive(!inactive);

            FindGameObjectsResponse response = ExecuteWithSelection(includeInactive: inactive, _root);

            Assert.That(response.Results.Single().Name, Is.EqualTo(RootName));
            Assert.That(response.Message, Is.Null);
        }

        /// <summary>
        /// Verifies a search that only an inactive object matches names the option that finds it. The advice to try another
        /// search mode would lead away from it.
        /// </summary>
        [TestCase(SearchMode.exact, GrandChildName)]
        [TestCase(SearchMode.contains, "SearchFixtureGrandChild")]
        [TestCase(SearchMode.regex, "^FindSearchFixtureGrandChild$")]
        public void ExecuteAsync_WithOnlyAnInactiveMatch_SaysThatItIsLeftOut(SearchMode searchMode, string namePattern)
        {
            SwitchOffGrandChild();

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = namePattern,
                SearchMode = searchMode
            });

            Assert.That(response.Success, Is.True);
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("1 of 1 matching GameObjects"));
            Assert.That(response.Message, Does.Contain("--include-inactive"));
            Assert.That(response.Message, Does.Not.Contain("--search-mode"));
        }

        /// <summary>
        /// Verifies the count of inactive matches holds the objects that an inactive parent hides, but none that another
        /// filter keeps out.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithOnlyInactiveMatchesOfAFilter_CountsThoseThatPassIt()
        {
            GameObject child = _root.transform.Find(ChildName).gameObject;
            child.tag = "EditorOnly";
            child.transform.Find(GrandChildName).gameObject.tag = "EditorOnly";
            _root.SetActive(false);

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = "FindSearchFixture",
                SearchMode = SearchMode.contains,
                Tag = "EditorOnly"
            });

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("2 of 2 matching GameObjects"));
        }

        /// <summary>
        /// Verifies an active match is returned without a word about the inactive ones.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnActiveMatchNextToAnInactiveOne_HasNoMessage()
        {
            SwitchOffGrandChild();

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = "FindSearchFixture",
                SearchMode = SearchMode.contains
            });

            Assert.That(response.Results.Select(result => result.Name).ToArray(), Is.EquivalentTo(new[] { RootName, ChildName }));
            Assert.That(response.Message, Is.Null);
        }

        /// <summary>
        /// Verifies a script that Unity cannot find is counted on its object, because Components cannot list it, and that an
        /// object without one does not mention the count.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAScriptUnityCannotFind_CountsIt()
        {
            AddScriptUnityCannotFind(_root.transform.Find(ChildName).gameObject);

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = "FindSearchFixture",
                SearchMode = SearchMode.contains
            });

            FindGameObjectResult broken = response.Results.Single(result => result.Name == ChildName);
            Assert.That(broken.MissingScriptCount, Is.EqualTo(1));
            Assert.That(broken.Components.Select(component => component.Type).ToArray(), Is.EqualTo(new[] { "Transform" }));
            Assert.That(JsonConvert.SerializeObject(broken), Does.Contain("\"MissingScriptCount\":1"));
            Assert.That(
                JsonConvert.SerializeObject(response.Results.Single(result => result.Name == RootName)),
                Does.Not.Contain("MissingScriptCount"));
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
        /// Verifies a tag the project does not have, also one in another letter case, is refused with the tags it has and
        /// writes nothing to the Console: an empty answer would look as if no object had the tag.
        /// </summary>
        [TestCase("NoSuchTag")]
        [TestCase("mainCamera")]
        public void ExecuteAsync_WithATagTheProjectDoesNotHave_RefusesItWithTheKnownTags(string tag)
        {
            _root.transform.Find(ChildName).gameObject.tag = "EditorOnly";

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = ChildName,
                Tag = tag
            });

            Assert.That(response.Success, Is.False);
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ErrorMessage, Does.StartWith($"--tag '{tag}' "));
            Assert.That(response.ErrorMessage, Does.Contain("EditorOnly, MainCamera, Player"));
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies a number outside Unity's 32 layers is refused with the named layers of the project, and that the first
        /// layer and the last one, which has no name, are not.
        /// </summary>
        [TestCase(-1, false)]
        [TestCase(0, true)]
        [TestCase(31, true)]
        [TestCase(32, false)]
        public void ExecuteAsync_WithALayerNumber_RefusesOnlyWhatIsNoLayer(int layer, bool isLayer)
        {
            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = ChildName,
                Layer = layer
            });

            Assert.That(response.Success, Is.EqualTo(isLayer));
            Assert.That(response.Results.Length, Is.EqualTo(layer == 0 ? 1 : 0));
            if (!isLayer)
            {
                Assert.That(response.ErrorMessage, Does.StartWith($"--layer {layer} "));
                Assert.That(response.ErrorMessage, Does.Contain("4 Water, 5 UI"));
            }
        }

        /// <summary>
        /// Verifies the selected mode refuses each search option it does not use: the whole selection would look like the
        /// objects that match it.
        /// </summary>
        [TestCase("--name-pattern")]
        [TestCase("--required-components")]
        [TestCase("--tag")]
        [TestCase("--layer")]
        public void ExecuteAsync_WithASearchOptionForTheSelection_RefusesIt(string option)
        {
            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                SearchMode = SearchMode.selected,
                NamePattern = option == "--name-pattern" ? RootName : "",
                RequiredComponents = option == "--required-components" ? new[] { "Transform" } : new string[0],
                Tag = option == "--tag" ? "Untagged" : "",
                Layer = option == "--layer" ? 0 : (int?)null
            });

            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorMessage, Does.Contain($"cannot be combined with {option}."));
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

        // Also the tests of get-hierarchy need such an object.
        internal static void AddScriptUnityCannotFind(GameObject gameObject)
        {
            SerializedObject script = new(gameObject.AddComponent<EventSystem>());
            script.FindProperty("m_Script").objectReferenceValue = null;
            script.ApplyModifiedPropertiesWithoutUndo();
        }

        private GameObject SwitchOffGrandChild()
        {
            GameObject grandChild = _root.transform.Find($"{ChildName}/{GrandChildName}").gameObject;
            grandChild.SetActive(false);
            return grandChild;
        }

        private FindGameObjectsResponse ExecuteWithSelection(bool includeInactive, params GameObject[] selected)
        {
            Object[] previousSelection = Selection.objects;
            Selection.objects = selected;
            try
            {
                return Execute(new FindGameObjectsSchema
                {
                    SearchMode = SearchMode.selected,
                    IncludeInactive = includeInactive
                });
            }
            finally
            {
                Selection.objects = previousSelection;
            }
        }

        private FindGameObjectsResponse Execute(FindGameObjectsSchema parameters)
        {
            System.Threading.Tasks.Task<FindGameObjectsResponse> task = _useCase.ExecuteAsync(parameters, CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }
    }
}
