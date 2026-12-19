using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how tracks find their objects in the loaded scenes and what each captured frame's slot holds.
    /// </summary>
    public sealed class RecordingTrackSamplerTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private string _root;

        [SetUp]
        public void SetUp()
        {
            // A unique root name keeps objects other tests or the open scene left behind out of the match.
            _root = "TrackRoot" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject gameObject in _created)
            {
                if (gameObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(gameObject);
                }
            }

            _created.Clear();
        }

        private GameObject Create(string name, Transform parent)
        {
            GameObject gameObject = new GameObject(name);
            if (parent != null)
            {
                gameObject.transform.SetParent(parent, false);
            }
            else
            {
                _created.Add(gameObject);
            }

            return gameObject;
        }

        private RecordingTrackSampler CreateSampler(params string[] specs)
        {
            return CreateSamplerWithReader(null, specs);
        }

        private RecordingTrackSampler CreateSamplerWithReader(Func<MemberInfo, object, object> reader, params string[] specs)
        {
            RecordingTrackTypeCatalog catalog = new RecordingTrackTypeCatalog(
                new List<Type> { typeof(RecordingTrackFixture), typeof(Transform) },
                AppDomain.CurrentDomain.GetAssemblies());
            List<RecordingTrackBinding> bindings = new List<RecordingTrackBinding>();
            foreach (string text in specs)
            {
                RecordingTrackSpecParseResult parsed = RecordingTrackSpecParser.Parse(text);
                Assert.That(parsed.Error, Is.Null);
                RecordingTrackBindingResult bound = RecordingTrackMemberResolver.Resolve(parsed.Spec, catalog);
                Assert.That(bound.Error, Is.Null);
                bindings.Add(bound.Binding);
            }

            return new RecordingTrackSampler(bindings, new RecordingTrackObjectLocator(), reader);
        }

        /// <summary>
        /// What: an anchored path reads the field of the component on the object at that path.
        /// </summary>
        [Test]
        public void Sample_AnchoredPath_ReadsField()
        {
            GameObject root = Create(_root, null);
            GameObject player = Create("Player", root.transform);
            player.AddComponent<RecordingTrackFixture>().Speed = 4.25f;
            RecordingTrackSampler sampler = CreateSampler($"/{_root}/Player:RecordingTrackFixture.Speed");

            RecordingTrackSlot[] slots = sampler.Sample();

            Assert.That(slots[0].State, Is.EqualTo(RecordingTrackSlotState.Value));
            Assert.That(slots[0].Value, Is.EqualTo(4.25f));
        }

        /// <summary>
        /// What: a relative multi-segment path matches below any depth, and an anchored path does not match a nested object.
        /// </summary>
        [Test]
        public void Sample_RelativeAndAnchoredPaths_MatchDifferently()
        {
            GameObject root = Create(_root, null);
            GameObject level = Create("Level", root.transform);
            GameObject player = Create("Player", level.transform);
            player.AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSampler(
                $"Level/Player:RecordingTrackFixture.Speed",
                $"/Level/Player:RecordingTrackFixture.Speed");

            RecordingTrackSlot[] slots = sampler.Sample();

            Assert.That(slots[0].State, Is.EqualTo(RecordingTrackSlotState.Value));
            Assert.That(slots[1].State, Is.EqualTo(RecordingTrackSlotState.Missing));
        }

        /// <summary>
        /// What: an inactive object is still found and read.
        /// </summary>
        [Test]
        public void Sample_InactiveObject_IsRead()
        {
            GameObject root = Create(_root, null);
            GameObject player = Create("Player", root.transform);
            player.AddComponent<RecordingTrackFixture>();
            player.SetActive(false);
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Speed");

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Value));
        }

        /// <summary>
        /// What: two objects at the same path make the slot ambiguous, and the start check reports it.
        /// </summary>
        [Test]
        public void Sample_DuplicatePath_IsAmbiguous()
        {
            GameObject root = Create(_root, null);
            Create("Enemy", root.transform).AddComponent<RecordingTrackFixture>();
            Create("Enemy", root.transform).AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Enemy:RecordingTrackFixture.Speed");

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Ambiguous));
            Assert.That(sampler.FindStartProblem(), Does.Contain("Enemy"));
        }

        /// <summary>
        /// What: two components of the tracked type on one object make the slot ambiguous, and the start check reports it.
        /// </summary>
        [Test]
        public void Sample_DuplicateComponent_IsAmbiguous()
        {
            GameObject root = Create(_root, null);
            GameObject player = Create("Player", root.transform);
            player.AddComponent<RecordingTrackFixture>();
            player.AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Speed");

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Ambiguous));
            Assert.That(sampler.FindStartProblem(), Does.Contain("RecordingTrackFixture"));
        }

        /// <summary>
        /// What: an object that does not exist yet is missing, does not fail the start check, and is read once it appears.
        /// </summary>
        [Test]
        public void Sample_ObjectSpawnedLater_IsMissingThenRead()
        {
            RecordingTrackSampler sampler = CreateSampler($"/{_root}/Player:RecordingTrackFixture.Speed");

            Assert.That(sampler.FindStartProblem(), Is.Null);
            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Missing));

            GameObject root = Create(_root, null);
            Create("Player", root.transform).AddComponent<RecordingTrackFixture>();

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Value));
        }

        /// <summary>
        /// What: an object without the tracked component is missing.
        /// </summary>
        [Test]
        public void Sample_AbsentComponent_IsMissing()
        {
            GameObject root = Create(_root, null);
            Create("Player", root.transform);
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Speed");

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Missing));
        }

        /// <summary>
        /// What: a bound object keeps being read after it is renamed, and is looked up again after it is destroyed.
        /// </summary>
        [Test]
        public void Sample_RenamedThenDestroyed_StaysBoundThenRebinds()
        {
            GameObject root = Create(_root, null);
            GameObject first = Create("Player", root.transform);
            first.AddComponent<RecordingTrackFixture>().Speed = 1f;
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Speed");
            sampler.Sample();

            first.name = "Renamed";
            Assert.That(sampler.Sample()[0].Value, Is.EqualTo(1f));

            UnityEngine.Object.DestroyImmediate(first);
            GameObject second = Create("Player", root.transform);
            second.AddComponent<RecordingTrackFixture>().Speed = 2f;
            Assert.That(sampler.Sample()[0].Value, Is.EqualTo(2f));
        }

        /// <summary>
        /// What: a destroyed component keeps its object pinned; the slot is missing until a new component is added to the same object.
        /// </summary>
        [Test]
        public void Sample_ComponentReplaced_RebindsOnSameObject()
        {
            GameObject root = Create(_root, null);
            GameObject player = Create("Player", root.transform);
            RecordingTrackFixture first = player.AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Speed");
            sampler.Sample();

            UnityEngine.Object.DestroyImmediate(first);
            player.name = "Renamed";
            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Missing));

            player.AddComponent<RecordingTrackFixture>().Speed = 3f;
            Assert.That(sampler.Sample()[0].Value, Is.EqualTo(3f));
        }

        /// <summary>
        /// What: a null reference partway along the chain gives a null slot, not an error.
        /// </summary>
        [Test]
        public void Sample_NullIntermediate_IsNull()
        {
            GameObject root = Create(_root, null);
            Create("Player", root.transform).AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:RecordingTrackFixture.Stats.Next.Level");

            Assert.That(sampler.Sample()[0].State, Is.EqualTo(RecordingTrackSlotState.Null));
        }

        /// <summary>
        /// What: a read that throws becomes an error slot with the innermost message, and the other tracks are still read.
        /// </summary>
        [Test]
        public void Sample_ThrowingRead_IsErrorAndOthersContinue()
        {
            GameObject root = Create(_root, null);
            Create("Player", root.transform).AddComponent<RecordingTrackFixture>();
            RecordingTrackSampler sampler = CreateSamplerWithReader(
                (member, target) =>
                {
                    if (member.Name == "Ratio")
                    {
                        throw new TargetInvocationException(new InvalidOperationException("boom"));
                    }

                    return ((FieldInfo)member).GetValue(target);
                },
                $"{_root}/Player:RecordingTrackFixture.Ratio",
                $"{_root}/Player:RecordingTrackFixture.Speed");

            RecordingTrackSlot[] slots = sampler.Sample();

            Assert.That(slots[0].State, Is.EqualTo(RecordingTrackSlotState.Error));
            Assert.That(slots[0].Error, Is.EqualTo("boom"));
            Assert.That(slots[1].State, Is.EqualTo(RecordingTrackSlotState.Value));
        }

        /// <summary>
        /// What: enums are read by name, strings are capped, and long values keep full precision.
        /// </summary>
        [Test]
        public void Sample_ScalarKinds_AreConverted()
        {
            GameObject root = Create(_root, null);
            RecordingTrackFixture fixture = Create("Player", root.transform).AddComponent<RecordingTrackFixture>();
            fixture.Mode = RecordingTrackFixtureMode.Chase;
            fixture.Title = new string('x', 300);
            fixture.BigNumber = 9007199254740993L;
            RecordingTrackSampler sampler = CreateSampler(
                $"{_root}/Player:RecordingTrackFixture.Mode",
                $"{_root}/Player:RecordingTrackFixture.Title",
                $"{_root}/Player:RecordingTrackFixture.BigNumber");

            RecordingTrackSlot[] slots = sampler.Sample();

            Assert.That(slots[0].Value, Is.EqualTo("Chase"));
            Assert.That(((string)slots[1].Value).Length, Is.EqualTo(RecordingTrackSampler.MaxStringLength));
            Assert.That(slots[2].Value, Is.EqualTo(9007199254740993L));
        }

        /// <summary>
        /// What: an allowlisted engine property is read through the chain.
        /// </summary>
        [Test]
        public void Sample_TransformPosition_IsRead()
        {
            GameObject root = Create(_root, null);
            GameObject player = Create("Player", root.transform);
            player.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            RecordingTrackSampler sampler = CreateSampler($"{_root}/Player:Transform.localPosition.y");

            Assert.That(sampler.Sample()[0].Value, Is.EqualTo(2.5f));
        }
    }
}
