using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies what find-game-objects and get-hierarchy see of objects kept across scene loads, and how a
    /// search answers when it is cancelled while it reads components.
    /// </summary>
    public sealed class SceneSearchInPlayModeTests
    {
        private const string KeptName = "SceneSearchFixture Kept (1)";
        private const string KeptChildName = "SceneSearchFixtureKeptChild";
        private const string CancellingName = "SceneSearchFixtureCancelling";

        private readonly List<GameObject> _created = new();
        private FindGameObjectsUseCase _useCase;

        [SetUp]
        public void SetUp()
        {
            _useCase = new FindGameObjectsUseCase(new GameObjectFinderService(), new ComponentSerializer());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject created in _created)
            {
                UnityEngine.Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        /// <summary>
        /// Verifies a name search reaches objects in the DontDestroyOnLoad scene and those below them.
        /// </summary>
        [TestCase(SearchMode.exact, KeptChildName)]
        [TestCase(SearchMode.contains, "FixtureKeptChi")]
        [TestCase(SearchMode.regex, "(?i)^scenesearchfixturekeptchild$")]
        public void ExecuteAsync_WithAKeptObject_FindsIt(SearchMode searchMode, string pattern)
        {
            CreateKeptObject();

            FindGameObjectsResponse response = Execute(
                new FindGameObjectsSchema { NamePattern = pattern, SearchMode = searchMode });

            Assert.That(
                response.Results.Select(result => result.Path).ToArray(),
                Is.EqualTo(new[] { $"{KeptName}/{KeptChildName}" }));
        }

        /// <summary>
        /// Verifies an inactive kept object is found by path and by name when inactive objects are requested,
        /// and is left out otherwise.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithAnInactiveKeptObject_FollowsIncludeInactive()
        {
            CreateKeptObject().SetActive(false);

            FindGameObjectsResponse byPath = Execute(new FindGameObjectsSchema
            {
                NamePattern = $"/{KeptName}/{KeptChildName}",
                SearchMode = SearchMode.path,
                IncludeInactive = true
            });
            FindGameObjectsResponse byName = Execute(
                new FindGameObjectsSchema { NamePattern = KeptName, IncludeInactive = true });
            FindGameObjectsResponse activeOnly = Execute(new FindGameObjectsSchema { NamePattern = KeptName });

            Assert.That(byPath.TotalFound, Is.EqualTo(1));
            Assert.That(byName.TotalFound, Is.EqualTo(1));
            Assert.That(activeOnly.TotalFound, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies the helper object used to reach the DontDestroyOnLoad scene shows in no later answer of
        /// the same frame.
        /// </summary>
        [Test]
        public void GetHierarchyNodes_TwiceInOneFrame_ReturnsTheSameObjects()
        {
            CreateKeptObject();
            HierarchyService service = new HierarchyService();

            string[] first = service.GetHierarchyNodes(new HierarchyOptions()).Select(node => node.name).ToArray();
            string[] second = service.GetHierarchyNodes(new HierarchyOptions()).Select(node => node.name).ToArray();

            Assert.That(first, Does.Contain(KeptName));
            Assert.That(second, Is.EqualTo(first));
        }

        /// <summary>
        /// Verifies a cancel that arrives while components are read ends the search as a cancellation, not as
        /// a failed search with an error in the Console.
        /// </summary>
        [Test]
        public void ExecuteAsync_WhenCancelledWhileReadingComponents_ThrowsTheCancellation()
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            for (int i = 0; i < 2; i++)
            {
                GameObject target = new GameObject(CancellingName);
                _created.Add(target);
                target.AddComponent<SerializationProbe>().OnSerialize = cancellation.Cancel;
            }

            Assert.Throws<OperationCanceledException>(
                () => _useCase.ExecuteAsync(
                    new FindGameObjectsSchema { NamePattern = CancellingName },
                    cancellation.Token));
            Assert.That(cancellation.IsCancellationRequested, Is.True);
        }

        private GameObject CreateKeptObject()
        {
            GameObject kept = new GameObject(KeptName);
            _created.Add(kept);
            GameObject child = new GameObject(KeptChildName);
            child.transform.SetParent(kept.transform);
            UnityEngine.Object.DontDestroyOnLoad(kept);
            return kept;
        }

        private FindGameObjectsResponse Execute(FindGameObjectsSchema parameters)
        {
            return _useCase.ExecuteAsync(parameters, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Runs an action when Unity serializes it, which happens inside the search while it reads components.
        /// </summary>
        private sealed class SerializationProbe : MonoBehaviour, ISerializationCallbackReceiver
        {
            public Action OnSerialize { get; set; }

            public void OnBeforeSerialize()
            {
                OnSerialize?.Invoke();
            }

            public void OnAfterDeserialize()
            {
            }
        }
    }
}
