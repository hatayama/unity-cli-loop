using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how the hierarchy service resolves a root path against the loaded scene roots and skips
    /// inactive roots, on temporary GameObjects with names no other object uses.
    /// </summary>
    public sealed class HierarchyServiceRootPathTests
    {
        private const string RootName = "HierarchyRootPathFixtureRoot";
        private const string ChildName = "HierarchyRootPathFixtureChild";
        private const string LeafName = "HierarchyRootPathFixtureLeaf";

        private GameObject _root;
        private HierarchyService _service;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject(RootName);
            GameObject child = new GameObject(ChildName);
            child.transform.SetParent(_root.transform);
            GameObject leaf = new GameObject(LeafName);
            leaf.transform.SetParent(child.transform);
            _service = new HierarchyService();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        /// <summary>
        /// Verifies a slash-prefixed path that names the root starts the traversal at the named descendant.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_WithAnAbsolutePathThroughTheRoot_StartsAtThatDescendant()
        {
            List<HierarchyNode> nodes = GetNodes($"/{RootName}/{ChildName}");

            Assert.That(nodes.Select(node => node.name).ToArray(), Is.EqualTo(new[] { ChildName, LeafName }));
            Assert.That(nodes[0].parent, Is.Null);
        }

        /// <summary>
        /// Verifies a path that omits the root name is looked up below each scene root.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_WithAPathBelowARoot_FindsItUnderThatRoot()
        {
            List<HierarchyNode> nodes = GetNodes($"{ChildName}/{LeafName}");

            Assert.That(nodes.Select(node => node.name).ToArray(), Is.EqualTo(new[] { LeafName }));
        }

        /// <summary>
        /// Verifies a slash-prefixed root name resolves to that root itself.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_WithASlashPrefixedRootName_StartsAtTheRoot()
        {
            List<HierarchyNode> nodes = GetNodes("/" + RootName);

            Assert.That(nodes.Select(node => node.name).ToArray(), Is.EqualTo(new[] { RootName, ChildName, LeafName }));
        }

        /// <summary>
        /// Verifies a bare slash selects every scene root, including the fixture root and its children.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_WithOnlyASlash_IncludesEverySceneRoot()
        {
            List<HierarchyNode> nodes = GetNodes("/");

            HierarchyNode root = nodes.Single(node => node.name == RootName);
            Assert.That(root.parent, Is.Null);
            Assert.That(nodes.Any(node => node.name == LeafName), Is.True);
        }

        /// <summary>
        /// Verifies a root path that matches no object, including one that differs only in letter case, is
        /// refused with the path and a way to find the right one, instead of an empty tree.
        /// </summary>
        [TestCase(RootName + "/MissingChild")]
        [TestCase("hierarchyrootpathfixtureroot")]
        public void ExecuteAsync_WithARootPathThatMatchesNothing_IsRefused(string rootPath)
        {
            UnityCliLoopToolParameterValidationException exception =
                Assert.Throws<UnityCliLoopToolParameterValidationException>(
                    () => Execute(new GetHierarchySchema { RootPath = rootPath }));

            Assert.That(exception.Message, Does.Contain($"'{rootPath}'"));
            Assert.That(exception.Message, Does.Contain("find-game-objects"));
        }

        /// <summary>
        /// Verifies the search that the refusal suggests is spelled out for the last name of the path, with
        /// its special characters escaped, and matches the object whose letter case differs.
        /// </summary>
        [TestCase("Fixture Cube (1)", "Parent/fixture cube (1)")]
        [TestCase("Fixture.Cube[2]+$|?*{3}#", "fixture.cube[2]+$|?*{3}#/")]
        [TestCase("Fixture's \\ ^ \"<Cube>\" & `x`", "FIXTURE's \\ ^ \"<Cube>\" & `x`")]
        public void ExecuteAsync_WithARootPathThatMatchesNothing_SuggestsASearchThatFindsTheObject(
            string objectName,
            string wrongPath)
        {
            _root.name = objectName;
            UnityCliLoopToolParameterValidationException exception =
                Assert.Throws<UnityCliLoopToolParameterValidationException>(
                    () => Execute(new GetHierarchySchema { RootPath = wrongPath }));

            Match suggestion = Regex.Match(exception.Message, "--name-pattern '([^']*)' --include-inactive`");
            Assert.That(suggestion.Success, Is.True, exception.Message);
            string pattern = suggestion.Groups[1].Value;
            Assert.That(
                GameObjectSearchFilters.MatchesNamePattern(_root, pattern, SearchMode.regex), Is.True, pattern);
            // The answer is JSON inside a shell command, and these characters read differently in one of the two.
            Assert.That(pattern.IndexOfAny("\\\"`<>&".ToCharArray()), Is.EqualTo(-1), pattern);
        }

        /// <summary>
        /// Verifies an inactive object named by the root path, left out on request, is not answered with an
        /// unexplained empty tree.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnInactiveRootPathLeftOut_SaysThatItIsInactive()
        {
            _root.SetActive(false);
            string childPath = $"{RootName}/{ChildName}";

            GetHierarchyResponse response = Execute(
                new GetHierarchySchema { RootPath = childPath, IncludeInactive = false });

            Assert.That(response.Success, Is.True);
            Assert.That(response.Hierarchy, Is.Empty);
            Assert.That(response.Message, Does.Contain($"'{childPath}' is inactive"));
            Assert.That(response.Message, Does.Contain("--no-include-inactive"));
        }

        /// <summary>
        /// Verifies the selection mode says when inactive objects were left out, both when that leaves nothing
        /// and when active ones remain, and stays silent when they are included.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithInactiveSelectedObjectsLeftOut_SaysSo()
        {
            GameObject inactive = new GameObject("HierarchyRootPathFixtureInactive");
            inactive.SetActive(false);
            Object[] previousSelection = Selection.objects;
            try
            {
                Selection.objects = new Object[] { inactive };
                GetHierarchyResponse nothingLeft = Execute(
                    new GetHierarchySchema { UseSelection = true, IncludeInactive = false });
                Selection.objects = new Object[] { inactive, _root };
                GetHierarchyResponse oneLeft = Execute(
                    new GetHierarchySchema { UseSelection = true, IncludeInactive = false });
                GetHierarchyResponse all = Execute(new GetHierarchySchema { UseSelection = true });

                Assert.That(nothingLeft.Hierarchy, Is.Empty);
                Assert.That(nothingLeft.Message, Does.Contain("Every selected GameObject is inactive"));
                Assert.That(oneLeft.Hierarchy, Is.Not.Empty);
                Assert.That(oneLeft.Message, Does.Contain("1 of 2"));
                Assert.That(all.Message, Is.Null.Or.Empty);
            }
            finally
            {
                Selection.objects = previousSelection;
                Object.DestroyImmediate(inactive);
            }
        }

        /// <summary>
        /// Verifies the selection mode without a selection succeeds with an empty tree and says that nothing
        /// is selected.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithUseSelectionAndNothingSelected_SaysSo()
        {
            Object[] previousSelection = Selection.objects;
            Selection.objects = new Object[0];
            try
            {
                GetHierarchyResponse response = Execute(new GetHierarchySchema { UseSelection = true });

                Assert.That(response.Success, Is.True);
                Assert.That(response.Hierarchy, Is.Empty);
                Assert.That(response.Message, Is.EqualTo("No GameObjects are currently selected in Unity Editor."));
            }
            finally
            {
                Selection.objects = previousSelection;
            }
        }

        /// <summary>
        /// Verifies an inactive root is skipped unless inactive objects are requested.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_WithoutInactiveObjects_SkipsAnInactiveRoot()
        {
            _root.SetActive(false);

            List<HierarchyNode> activeOnly = _service.GetHierarchyNodes(
                new HierarchyOptions { RootPath = "/" + RootName, IncludeInactive = false });
            List<HierarchyNode> withInactive = _service.GetHierarchyNodes(
                new HierarchyOptions { RootPath = "/" + RootName, IncludeInactive = true });

            Assert.That(activeOnly, Is.Empty);
            Assert.That(withInactive.Select(node => node.name).First(), Is.EqualTo(RootName));
        }

        private static GetHierarchyResponse Execute(GetHierarchySchema parameters)
        {
            GetHierarchyUseCase useCase = new(
                new HierarchyService(),
                new HierarchySerializer(),
                GetHierarchyUseCase.DEFAULT_INLINE_BYTE_LIMIT);
            return useCase.ExecuteAsync(parameters, CancellationToken.None).GetAwaiter().GetResult();
        }

        private List<HierarchyNode> GetNodes(string rootPath)
        {
            return _service.GetHierarchyNodes(new HierarchyOptions { RootPath = rootPath });
        }
    }
}
