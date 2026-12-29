using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that a hierarchy path search tells a switched-off object, an object hidden by an inactive
    /// parent, and a missing object apart, and that a clipped search reports that more objects matched.
    /// </summary>
    public sealed class FindGameObjectsPathAndLimitTests
    {
        private const string RootName = "FgoPathFixtureRoot";
        private const string MiddleName = "FgoPathFixtureMiddle";
        private const string LeafName = "FgoPathFixtureLeaf";
        private const string FullPath = RootName + "/" + MiddleName + "/" + LeafName;

        private GameObject _root;
        private GameObject _middle;
        private GameObject _leaf;
        private FindGameObjectsUseCase _useCase;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject(RootName);
            _middle = new GameObject(MiddleName);
            _middle.transform.SetParent(_root.transform);
            _leaf = new GameObject(LeafName);
            _leaf.transform.SetParent(_middle.transform);
            _useCase = new FindGameObjectsUseCase(new GameObjectFinderService(), new ComponentSerializer());
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        /// <summary>
        /// Verifies an active object found by path reports both active states as true and carries no message.
        /// </summary>
        [Test]
        public void PathSearch_ActiveObject_ReportsBothActiveStates()
        {
            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: false));

            Assert.That(response.Results.Single().Path, Is.EqualTo(FullPath));
            Assert.That(response.Results.Single().ActiveSelf, Is.True);
            Assert.That(response.Results.Single().ActiveInHierarchy, Is.True);
            Assert.That(response.Message, Is.Null);
        }

        /// <summary>
        /// Verifies --include-inactive returns an object whose own switch is off and reports it as off.
        /// </summary>
        [Test]
        public void PathSearch_SwitchedOffObjectWithIncludeInactive_ReturnsIt()
        {
            _leaf.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: true));

            Assert.That(response.Results.Single().Name, Is.EqualTo(LeafName));
            Assert.That(response.Results.Single().ActiveSelf, Is.False);
            Assert.That(response.Results.Single().ActiveInHierarchy, Is.False);
        }

        /// <summary>
        /// Verifies a switched-off object is not returned without --include-inactive, and the message says an
        /// inactive object exists there instead of leaving the agent to conclude it is missing.
        /// </summary>
        [Test]
        public void PathSearch_SwitchedOffObjectWithoutIncludeInactive_ExplainsInsteadOfReturning()
        {
            _leaf.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: false));

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.TotalFound, Is.EqualTo(0));
            Assert.That(response.Message, Does.Contain("inactive"));
            Assert.That(response.Message, Does.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies --include-inactive finds an object under an inactive parent, which GameObject.Find misses,
        /// and reports it as switched on but hidden in the hierarchy.
        /// </summary>
        [Test]
        public void PathSearch_ObjectUnderInactiveParentWithIncludeInactive_ReportsHiddenByParent()
        {
            _middle.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: true));

            Assert.That(response.Results.Single().Name, Is.EqualTo(LeafName));
            Assert.That(response.Results.Single().ActiveSelf, Is.True);
            Assert.That(response.Results.Single().ActiveInHierarchy, Is.False);
        }

        /// <summary>
        /// Verifies an object hidden by an inactive parent is explained, not silently reported as missing,
        /// when --include-inactive is not passed.
        /// </summary>
        [Test]
        public void PathSearch_ObjectUnderInactiveParentWithoutIncludeInactive_ExplainsInsteadOfReturning()
        {
            _middle.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: false));

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies a relative path whose first name is an inactive non-root object still resolves with
        /// --include-inactive, matching how a relative path resolves for active objects.
        /// </summary>
        [Test]
        public void PathSearch_RelativePathFromInactiveMiddleObject_ResolvesWithIncludeInactive()
        {
            _middle.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch(MiddleName + "/" + LeafName, includeInactive: true));

            Assert.That(response.Results.Single().Path, Is.EqualTo(FullPath));
        }

        /// <summary>
        /// Verifies a path that starts with a slash only matches from a scene root, so a non-root first name
        /// finds nothing even when inactive objects are included.
        /// </summary>
        [Test]
        public void PathSearch_LeadingSlashWithNonRootFirstName_FindsNothing()
        {
            _middle.SetActive(false);

            FindGameObjectsResponse response = Execute(PathSearch("/" + MiddleName + "/" + LeafName, includeInactive: true));

            Assert.That(response.Results, Is.Empty);
        }

        /// <summary>
        /// Verifies a path with no object, active or inactive, says so, so an agent can trust the absence.
        /// </summary>
        [Test]
        public void PathSearch_MissingObject_SaysNothingExistsThere()
        {
            FindGameObjectsResponse response = Execute(PathSearch(RootName + "/NoSuchChild", includeInactive: false));

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("No GameObject"));
            Assert.That(response.Message, Does.Not.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies a path search applies the tag filter instead of ignoring it.
        /// </summary>
        [Test]
        public void PathSearch_WithMismatchingTag_ReturnsNothing()
        {
            FindGameObjectsSchema parameters = PathSearch(FullPath, includeInactive: false);
            parameters.Tag = "MainCamera";

            FindGameObjectsResponse response = Execute(parameters);

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("--tag"));
            Assert.That(response.Message, Does.Not.Contain("--layer"));
            Assert.That(response.Message, Does.Not.Contain("--required-components"));
            Assert.That(response.Message, Does.Not.Contain("--include-inactive"));
        }

        /// <summary>
        /// Verifies an inactive object that also fails the tag filter names both reasons, so the message does
        /// not promise that --include-inactive alone returns it.
        /// </summary>
        [Test]
        public void PathSearch_InactiveObjectWithMismatchingTag_NamesBothReasons()
        {
            _leaf.SetActive(false);
            FindGameObjectsSchema parameters = PathSearch(FullPath, includeInactive: false);
            parameters.Tag = "MainCamera";

            FindGameObjectsResponse response = Execute(parameters);

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Message, Does.Contain("--include-inactive"));
            Assert.That(response.Message, Does.Contain("--tag"));
        }

        /// <summary>
        /// Verifies a path whose object cannot be read is reported through ProcessingErrors and the message,
        /// instead of an empty result that looks like a clean miss.
        /// </summary>
        [Test]
        public void PathSearch_ObjectThatFailsToSerialize_ReportsTheFailure()
        {
            _useCase = new FindGameObjectsUseCase(new GameObjectFinderService(), new ThrowingComponentSerializer());
            LogAssert.Expect(LogType.Warning, new Regex(LeafName));

            FindGameObjectsResponse response = Execute(PathSearch(FullPath, includeInactive: false));

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ProcessingErrors.Single().GameObjectPath, Is.EqualTo(FullPath));
            Assert.That(response.Message, Does.Contain("ProcessingErrors"));
        }

        /// <summary>
        /// Verifies a name search reports an object it could not read through ProcessingErrors, and does not say that
        /// nothing has the name.
        /// </summary>
        [Test]
        public void NameSearch_ObjectThatFailsToSerialize_ReportsTheFailure()
        {
            _useCase = new FindGameObjectsUseCase(new GameObjectFinderService(), new ThrowingComponentSerializer());
            LogAssert.Expect(LogType.Warning, new Regex(LeafName));

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = LeafName,
                SearchMode = SearchMode.exact
            });

            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ProcessingErrors.Single().GameObjectName, Is.EqualTo(LeafName));
            Assert.That(response.Message, Is.Null);
        }

        /// <summary>
        /// Verifies a --max-count below 1 is rejected for a path search before anything is returned.
        /// </summary>
        [Test]
        public void PathSearch_MaxCountZero_IsRejected()
        {
            FindGameObjectsSchema parameters = PathSearch(FullPath, includeInactive: false);
            parameters.MaxCount = 0;

            FindGameObjectsResponse response = Execute(parameters);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ErrorMessage, Does.Contain("--max-count"));
        }

        /// <summary>
        /// Verifies a --max-count below 1 is rejected for a name search before anything is returned.
        /// </summary>
        [Test]
        public void NameSearch_NegativeMaxCount_IsRejected()
        {
            FindGameObjectsResponse response = Execute(ContainsSearch(maxCount: -1));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.ErrorMessage, Does.Contain("--max-count"));
        }

        /// <summary>
        /// Verifies a name search reports an object under an inactive parent as switched on but not active
        /// in the hierarchy, instead of a single active flag that hid the parent.
        /// </summary>
        [Test]
        public void NameSearch_ObjectUnderInactiveParent_ReportsBothActiveStates()
        {
            _middle.SetActive(false);

            FindGameObjectsResponse response = Execute(new FindGameObjectsSchema
            {
                NamePattern = LeafName,
                SearchMode = SearchMode.exact,
                IncludeInactive = true
            });

            Assert.That(response.Results.Single().ActiveSelf, Is.True);
            Assert.That(response.Results.Single().ActiveInHierarchy, Is.False);
        }

        /// <summary>
        /// Verifies a search clipped by --max-count says more objects matched.
        /// </summary>
        [Test]
        public void NameSearch_MoreMatchesThanMaxCount_ReportsHasMore()
        {
            FindGameObjectsResponse response = Execute(ContainsSearch(maxCount: 2));

            Assert.That(response.Results.Length, Is.EqualTo(2));
            Assert.That(response.TotalFound, Is.EqualTo(2));
            Assert.That(response.HasMore, Is.True);
            Assert.That(response.Message, Does.Contain("--max-count"));
        }

        /// <summary>
        /// Verifies a search whose matches exactly fill --max-count does not claim more matches exist.
        /// </summary>
        [Test]
        public void NameSearch_MatchesExactlyFillMaxCount_DoesNotReportHasMore()
        {
            FindGameObjectsResponse response = Execute(ContainsSearch(maxCount: 3));

            Assert.That(response.Results.Length, Is.EqualTo(3));
            Assert.That(response.HasMore, Is.False);
            Assert.That(response.Message, Is.Null);
        }

        private static FindGameObjectsSchema PathSearch(string path, bool includeInactive)
        {
            return new FindGameObjectsSchema
            {
                NamePattern = path,
                SearchMode = SearchMode.path,
                IncludeInactive = includeInactive
            };
        }

        private static FindGameObjectsSchema ContainsSearch(int maxCount)
        {
            return new FindGameObjectsSchema
            {
                NamePattern = "FgoPathFixture",
                SearchMode = SearchMode.contains,
                MaxCount = maxCount
            };
        }

        private FindGameObjectsResponse Execute(FindGameObjectsSchema parameters)
        {
            Task<FindGameObjectsResponse> task = _useCase.ExecuteAsync(parameters, CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }

        /// <summary>
        /// Fails for every object, as Unity does when it cannot read a component.
        /// </summary>
        internal sealed class ThrowingComponentSerializer : ComponentSerializer
        {
            public override ComponentInfo[] SerializeComponents(GameObject gameObject)
            {
                throw new System.InvalidOperationException("The component cannot be read.");
            }
        }
    }
}
