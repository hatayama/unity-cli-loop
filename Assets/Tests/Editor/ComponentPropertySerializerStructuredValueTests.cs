using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Tests.SerializedFieldFixtures;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that every Inspector-visible field of a component appears with a readable value, and that long or
    /// deep values are cut with a note.
    /// </summary>
    public sealed class ComponentPropertySerializerStructuredValueTests
    {
        private GameObject _host;
        private ComponentPropertySerializerStructuredFixture _fixture;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("StructuredHost");
            _fixture = _host.AddComponent<ComponentPropertySerializerStructuredFixture>();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_host);
        }

        /// <summary>
        /// Verifies integers of every width, doubles and characters keep their exact value.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersNumbersAndCharactersExactly()
        {
            _fixture.unsigned = 4000000000;
            _fixture.wide = 9007199254740993;
            _fixture.unsignedWide = ulong.MaxValue;
            _fixture.precise = 1.23456789012345;
            _fixture.letter = 'x';

            AssertValue("Unsigned", "Integer", "4000000000");
            AssertValue("Wide", "Integer", "9007199254740993");
            AssertValue("Unsigned Wide", "Integer", "18446744073709551615");
            AssertValue("Precise", "Float", "1.23456789012345");
            AssertValue("Letter", "Character", "'x'");
        }

        /// <summary>
        /// Verifies the integer structs and the hash of Unity are rendered with their components.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersIntegerStructs()
        {
            _fixture.cell = new Vector2Int(1, 2);
            _fixture.voxel = new Vector3Int(1, 2, 3);
            _fixture.area = new RectInt(1, 2, 3, 4);
            _fixture.volume = new BoundsInt(1, 2, 3, 4, 5, 6);
            _fixture.hash = new Hash128(0, 0, 0, 1);

            AssertValue("Cell", "Vector2Int", "{x:1,y:2}");
            AssertValue("Voxel", "Vector3Int", "{x:1,y:2,z:3}");
            AssertValue("Area", "RectInt", "{x:1,y:2,width:3,height:4}");
            AssertValue("Volume", "BoundsInt", "{position:{x:1,y:2,z:3},size:{x:4,y:5,z:6}}");
            AssertValue("Hash", "Hash128", $"'{_fixture.hash}'");
        }

        /// <summary>
        /// Verifies curves show their keys and gradients their colors.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersCurvesAndGradients()
        {
            _fixture.curve = new AnimationCurve(new Keyframe(0f, 1f, 2f, 3f));

            AssertValue(
                "Curve",
                "AnimationCurve",
                "{keys:{count:1,items:[{time:0.0,value:1.0,inTangent:2.0,outTangent:3.0}]},"
                + "preWrapMode:'ClampForever',postWrapMode:'ClampForever'}");
            JObject gradient = (JObject)Read("Gradient").Value;
            Assert.That((float)gradient["colorKeys"][0]["color"]["r"], Is.EqualTo(1f));
            Assert.That((float)gradient["alphaKeys"][0]["alpha"], Is.EqualTo(1f));
            Assert.That((string)gradient["mode"], Is.EqualTo("Blend"));
        }

        /// <summary>
        /// Verifies combined flags show their names and values without a name show their number, alone and in a list.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersFlagsAndUnnamedEnumValues()
        {
            _fixture.sides = ComponentPropertySerializerStructuredFixture.Sides.Left
                | ComponentPropertySerializerStructuredFixture.Sides.Top;
            _fixture.mode = (ComponentPropertySerializerStructuredFixture.Mode)7;
            _fixture.sideList.Add(_fixture.sides);
            _fixture.sideList.Add((ComponentPropertySerializerStructuredFixture.Sides)16);

            AssertValue("Sides", "Enum", "'Left, Top'");
            AssertValue("Mode", "Enum", "'7'");
            AssertValue("Side List", "Enum[]", "{count:2,items:['Left, Top','16']}");
        }

        /// <summary>
        /// Verifies arrays and lists show their element count and elements, also when they are empty.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersArraysAndLists()
        {
            _fixture.names.Add("a");

            AssertValue("Names", "string[]", "{count:1,items:['a']}");
            AssertValue("Numbers", "int[]", "{count:0,items:[]}");
            Assert.That(Read("Names").Omitted, Is.Null);
        }

        /// <summary>
        /// Verifies a long list shows its real element count, only the first ten elements, and a note about the rest.
        /// </summary>
        [Test]
        public void SerializeProperties_WithALongList_ShowsTheFirstTenElements()
        {
            _fixture.numbers = Enumerable.Range(0, 11).ToArray();

            ComponentPropertyInfo numbers = Read("Numbers");

            AssertValue("Numbers", "int[]", "{count:11,items:[0,1,2,3,4,5,6,7,8,9]}");
            Assert.That(numbers.Omitted, Does.Contain("execute-dynamic-code"));
        }

        /// <summary>
        /// Verifies serializable classes and lists of them show their serialized fields by name.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersNestedFields()
        {
            _fixture.stats = new ComponentPropertySerializerStructuredFixture.Stats
            {
                hp = 5,
                inner = new ComponentPropertySerializerStructuredFixture.Inner
                {
                    label = "deep",
                    sides = (ComponentPropertySerializerStructuredFixture.Sides)3
                }
            };
            _fixture.statList.Add(_fixture.stats);

            const string stats = "{hp:5,Speed:0,inner:{label:'deep',sides:'Left, Right',owner:{name:'None',type:'None',entityId:'0'}}}";
            AssertValue("Stats", "Stats", stats);
            AssertValue("Stat List", "Stats[]", "{count:1,items:[" + stats + "]}");
        }

        /// <summary>
        /// Verifies a managed reference shows its concrete type and fields, and an unset one is null.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersManagedReferencesWithTheirConcreteType()
        {
            AssertValue("Effect", "ManagedReference", "null");

            _fixture.effect = new ComponentPropertySerializerStructuredFixture.Heal
            {
                sides = (ComponentPropertySerializerStructuredFixture.Sides)3
            };

            string typeName = typeof(ComponentPropertySerializerStructuredFixture.Heal).FullName;
            AssertValue("Effect", "ManagedReference", $"{{type:'{typeName}',fields:{{sides:'Left, Right'}}}}");
        }

        /// <summary>
        /// Verifies lists of object references and of managed references are typed by their element and show each
        /// element like a single field of that kind.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersListsOfReferences()
        {
            _fixture.targets.Add(null);
            _fixture.effects.Add(null);
            _fixture.effects.Add(new ComponentPropertySerializerStructuredFixture.Heal());

            string typeName = typeof(ComponentPropertySerializerStructuredFixture.Heal).FullName;
            AssertValue("Targets", "GameObject[]", "{count:1,items:[{name:'None',type:'None',entityId:'0'}]}");
            AssertValue(
                "Effects",
                "ManagedReference[]",
                $"{{count:2,items:[null,{{type:'{typeName}',fields:{{sides:'None'}}}}]}}");
        }

        /// <summary>
        /// Verifies the materials of a renderer, a list of references in a built-in component, are typed Material[].
        /// </summary>
        [Test]
        public void SerializeProperties_TypesTheMaterialsOfARenderer()
        {
            MeshRenderer renderer = _host.AddComponent<MeshRenderer>();

            ComponentPropertyInfo[] properties = new ComponentPropertySerializer().SerializeProperties(renderer);

            Assert.That(properties.Single(property => property.Name == "Materials").Type, Is.EqualTo("Material[]"));
        }

        /// <summary>
        /// Verifies a fixed buffer is rendered as a list of its elements.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersFixedBuffers()
        {
            using (SerializedObject serializedObject = new(_fixture))
            {
                SerializedProperty cells = serializedObject.FindProperty("buffer.cells");
                cells.GetFixedBufferElementAtIndex(1).intValue = 7;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }

            AssertValue("Buffer", "FixedBufferCells", "{cells:{count:3,items:[0,7,0]}}");
        }

        /// <summary>
        /// Verifies an exposed reference tells an unset, a live and a deleted object apart.
        /// </summary>
        [Test]
        public void SerializeProperties_RendersExposedReferences()
        {
            AssertValue("Exposed", "ExposedReference", "{name:'None',type:'None',entityId:'0'}");

            GameObject target = new("ExposedTarget");
            _fixture.exposed.defaultValue = target;
            JObject live = (JObject)Read("Exposed").Value;
            UnityEngine.Object.DestroyImmediate(target);
            JObject deleted = (JObject)Read("Exposed").Value;

            Assert.That((string)live["name"], Is.EqualTo("ExposedTarget"));
            Assert.That((string)deleted["name"], Is.EqualTo("Missing"));
            Assert.That(deleted["entityId"], Is.EqualTo(live["entityId"]));
        }

        /// <summary>
        /// Verifies a managed reference whose class no longer exists is not reported as unset, and that the class is
        /// named.
        /// </summary>
        [Test]
        public void SerializeProperties_WithAManagedReferenceOfAMissingClass_SaysSo()
        {
            const string prefabPath = "Assets/Tests/Editor/ManagedReferenceMissingClass.prefab";
            GameObject contents = null;
            try
            {
                ManagedReferenceFixture source = _host.AddComponent<ManagedReferenceFixture>();
                source.kept = new ManagedReferenceFixture.Kept();
                source.renamed = new ManagedReferenceFixture.Renamed();
                PrefabUtility.SaveAsPrefabAsset(_host, prefabPath);
                // The saved data names a class that does not exist, as after a rename in the code.
                string saved = File.ReadAllText(prefabPath);
                File.WriteAllText(prefabPath, saved.Replace("ManagedReferenceFixture/Renamed", "ManagedReferenceFixture/OldName"));
                AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
                contents = PrefabUtility.LoadPrefabContents(prefabPath);

                Dictionary<string, ComponentPropertyInfo> properties = new ComponentPropertySerializer()
                    .SerializeProperties(contents.GetComponent<ManagedReferenceFixture>())
                    .ToDictionary(property => property.Name);

                Assert.That(properties["Renamed"].Value, Is.EqualTo("<unset, or its class is missing>"));
                Assert.That(
                    properties["Renamed"].Omitted,
                    Does.Contain("io.github.hatayama.UnityCliLoop.Tests.SerializedFieldFixtures.ManagedReferenceFixture+OldName"));
                Assert.That(properties["Kept"].Omitted, Is.Null);
            }
            finally
            {
                if (contents != null)
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }

                AssetDatabase.DeleteAsset(prefabPath);
            }
        }

        /// <summary>
        /// Verifies a managed reference that contains itself ends and says that it was cut.
        /// </summary>
        [Test]
        public void SerializeProperties_WithACyclicManagedReference_Ends()
        {
            ComponentPropertySerializerStructuredFixture.Link link = new();
            link.next = link;
            _fixture.effect = link;

            ComponentPropertyInfo effect = Read("Effect");

            Assert.That(effect.Value.ToString(), Does.Contain("not opened"));
            Assert.That(effect.Omitted, Does.Contain("execute-dynamic-code"));
        }

        /// <summary>
        /// Verifies the handler wired to an event is readable down to its target and method.
        /// </summary>
        [Test]
        public void SerializeProperties_ShowsWiredEventHandlers()
        {
            UnityEventTools.AddVoidPersistentListener(_fixture.onDone, _fixture.Handle);

            ComponentPropertyInfo onDone = Read("On Done");

            JToken call = ((JObject)onDone.Value).SelectToken("m_PersistentCalls.m_Calls.items[0]");
            Assert.That((string)call["m_MethodName"], Is.EqualTo("Handle"));
            Assert.That((string)call["m_Target"]["name"], Is.EqualTo("StructuredHost"));
            Assert.That(onDone.Omitted, Is.Null);
        }

        /// <summary>
        /// Verifies one large field is cut at the value limit, says so, and leaves the following fields readable.
        /// </summary>
        [Test]
        public void SerializeProperties_WithALargeField_CutsItAndKeepsTheOthers()
        {
            for (int i = 0; i < 10; i++)
            {
                ComponentPropertySerializerStructuredFixture.Row row = new();
                row.cells = Enumerable.Range(0, 10).ToArray();
                _fixture.rows.Add(row);
            }

            ComponentPropertyInfo rows = Read("Rows");
            int shownCells = ((JObject)rows.Value).SelectTokens("items[*].cells.items[*]").Count();

            Assert.That((int)((JObject)rows.Value)["count"], Is.EqualTo(10));
            Assert.That(shownCells, Is.InRange(10, 99));
            Assert.That(rows.Omitted, Does.Contain("execute-dynamic-code"));
            AssertValue("Last", "Integer", "1");
        }

        /// <summary>
        /// Verifies a component whose modules hold hundreds of nested values stays short, and that every module still
        /// tells whether it is enabled.
        /// </summary>
        [Test]
        public void SerializeProperties_WithAParticleSystem_ListsEveryModuleAndStaysShort()
        {
            ParticleSystem particles = _host.AddComponent<ParticleSystem>();

            ComponentPropertyInfo[] properties = new ComponentPropertySerializer().SerializeProperties(particles);

            JObject[] modules = properties
                .Where(property => property.Type.EndsWith("Module", StringComparison.Ordinal))
                .Select(property => (JObject)property.Value)
                .ToArray();
            Assert.That(modules.Length, Is.GreaterThan(20));
            Assert.That(modules, Has.All.Matches<JObject>(module => module["enabled"] != null));
            Assert.That(JArray.FromObject(properties).ToString(Newtonsoft.Json.Formatting.None).Length, Is.LessThan(10000));
        }

        private ComponentPropertyInfo Read(string name)
        {
            return new ComponentPropertySerializer().SerializeProperties(_fixture).Single(property => property.Name == name);
        }

        private void AssertValue(string name, string expectedType, string expectedJson)
        {
            ComponentPropertyInfo property = Read(name);
            Assert.That(property.Type, Is.EqualTo(expectedType));
            // Written and read again, because the caller sees the text.
            string actual = Newtonsoft.Json.JsonConvert.SerializeObject(property.Value);
            Assert.That(JToken.DeepEquals(JToken.Parse(actual), JToken.Parse(expectedJson)), Is.True, actual);
        }
    }

    /// <summary>
    /// Component with one field per serialized kind that has parts, is exact, or can be large.
    /// </summary>
    internal sealed class ComponentPropertySerializerStructuredFixture : MonoBehaviour
    {
        internal enum Mode
        {
            First,
            Second
        }

        [Flags]
        internal enum Sides
        {
            None = 0,
            Left = 1,
            Right = 2,
            Top = 4
        }

        internal interface IEffect
        {
        }

        [Serializable]
        internal sealed class Heal : IEffect
        {
            public Sides sides;
        }

        [Serializable]
        internal sealed class Link : IEffect
        {
            [SerializeReference] public IEffect next;
        }

        [Serializable]
        internal class StatsBase
        {
            public int hp;

            [field: SerializeField] public int Speed { get; private set; }
        }

        [Serializable]
        internal sealed class Stats : StatsBase
        {
            public Inner inner;
        }

        [Serializable]
        internal struct Inner
        {
            public string label;
            public Sides sides;
            public GameObject owner;
        }

        [Serializable]
        internal sealed class Row
        {
            public int[] cells;
        }

        public uint unsigned;
        public long wide;
        public ulong unsignedWide;
        public double precise;
        public char letter;
        public Vector2Int cell;
        public Vector3Int voxel;
        public RectInt area;
        public BoundsInt volume;
        public Hash128 hash;
        public AnimationCurve curve = new();
        public Gradient gradient = new();
        public Mode mode;
        public Sides sides;
        public List<Sides> sideList = new();
        public int[] numbers = new int[0];
        public List<string> names = new();
        public Stats stats = new();
        public List<Stats> statList = new();
        [SerializeReference] public IEffect effect;
        [SerializeReference] public List<IEffect> effects = new();
        public List<GameObject> targets = new();
        public ExposedReference<GameObject> exposed;
        public FixedBufferCells buffer;
        public UnityEvent onDone = new();
        public List<Row> rows = new();
        public int last = 1;

        public void Handle()
        {
        }
    }
}
