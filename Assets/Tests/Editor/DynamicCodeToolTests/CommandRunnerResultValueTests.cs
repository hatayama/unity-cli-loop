using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;
using DynamicExecutionContext = io.github.hatayama.UnityCliLoop.FirstPartyTools.ExecutionContext;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies what a value returned by a snippet becomes in the execution result: structured values become JSON,
    /// values that read well as text stay text, and the conversion always ends.
    /// </summary>
    public sealed class CommandRunnerResultValueTests
    {
        private const string ValueParameterName = "value";

        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            UloopDynamicCodePartialResults.Clear();
            foreach (GameObject gameObject in _gameObjects)
            {
                if (gameObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(gameObject);
                }
            }

            _gameObjects.Clear();
        }

        /// <summary>
        /// Verifies values that read well as text are returned as exactly the text their ToString gives.
        /// </summary>
        [TestCaseSource(nameof(TextValues))]
        public async Task ExecuteAsync_WhenTheValueReadsWellAsText_ReturnsItsText(object value)
        {
            ExecutionResult result = await RunAsync(value);

            Assert.That(result.Result, Is.EqualTo(value.ToString()));
            Assert.That(result.ResultOmitted, Is.Null);
        }

        private static IEnumerable<TestCaseData> TextValues()
        {
            yield return new TestCaseData("plain").SetName("string");
            yield return new TestCaseData("{\"a\":1}").SetName("string holding JSON");
            yield return new TestCaseData(42).SetName("int");
            yield return new TestCaseData(1.5f).SetName("float");
            yield return new TestCaseData(1.10m).SetName("decimal");
            yield return new TestCaseData(true).SetName("bool");
            yield return new TestCaseData(KeyCode.Space).SetName("enum");
            yield return new TestCaseData('x').SetName("char");
            yield return new TestCaseData(new DateTime(2024, 1, 2, 3, 4, 5)).SetName("DateTime");
            yield return new TestCaseData(TimeSpan.FromSeconds(90)).SetName("TimeSpan");
            yield return new TestCaseData(Guid.Empty).SetName("Guid");
            yield return new TestCaseData(typeof(Vector3)).SetName("Type");
            yield return new TestCaseData(new StringBuilder()).SetName("empty StringBuilder");
            yield return new TestCaseData(new InvalidOperationException("boom")).SetName("Exception");
            yield return new TestCaseData(new Version(1, 2)).SetName("type with its own ToString");
            yield return new TestCaseData(new NamedCollection()).SetName("collection with its own ToString");
            yield return new TestCaseData((Action)(() => { })).SetName("delegate");
            yield return new TestCaseData(new object()).SetName("object without public members");
        }

        /// <summary>
        /// Verifies a snippet without a value still returns an empty text.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenThereIsNoValue_ReturnsEmptyText()
        {
            ExecutionResult result = await RunAsync(null);

            Assert.That(result.Result, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies structured values are returned as JSON, with numbers and bool as JSON numbers and bool.
        /// </summary>
        [TestCaseSource(nameof(StructuredValues))]
        public async Task ExecuteAsync_WhenTheValueIsStructured_ReturnsJson(object value, string expectedJson)
        {
            ExecutionResult result = await RunAsync(value);

            AssertJson(result, expectedJson);
            Assert.That(result.ResultOmitted, Is.Null);
        }

        private static IEnumerable<TestCaseData> StructuredValues()
        {
            yield return Structured("array", new[] { 1, 2 }, "[1,2]");
            yield return Structured("array of arrays", new[] { new[] { 1 }, new int[0] }, "[[1],[]]");
            yield return Structured("two-dimensional array", new[,] { { 1, 2, 3 }, { 4, 5, 6 } }, "[[1,2,3],[4,5,6]]");
            yield return Structured("list", new List<string> { "a", null }, "['a',null]");
            yield return Structured("set", new HashSet<bool> { true }, "[true]");
            yield return Structured("lazy query", new[] { 1, 2 }.Select(i => i * 0.5f), "[0.5,1.0]");
            yield return Structured(
                "dictionary",
                new Dictionary<string, object> { ["n"] = 9007199254740993L, ["d"] = 1.1m, ["c"] = 'c', ["none"] = null },
                "{n:9007199254740993,d:1.1,c:'c',none:null}");
            yield return Structured("dictionary by enum", new Dictionary<KeyCode, int> { [KeyCode.A] = 1 }, "{A:1}");
            yield return Structured("non-generic dictionary", new Hashtable { [1] = "one" }, "{'1':'one'}");
            yield return Structured(
                "dictionary by structure",
                new Dictionary<Vector2Int, int> { [new Vector2Int(1, 2)] = 5 },
                "[{Key:{x:1,y:2},Value:5}]");
            yield return Structured("tuple", (1, "two"), "{Item1:1,Item2:'two'}");
            yield return Structured("anonymous type", new { name = "p", at = KeyCode.A }, "{name:'p',at:'A'}");
            yield return Structured("pair", new KeyValuePair<string, int>("k", 1), "{Key:'k',Value:1}");
            yield return Structured("class", new Stats { Level = 3 }, "{Level:3,Doubled:6,Inherited:'base'}");
            yield return Structured("JSON object", JObject.Parse("{a:[1,2.5,null]}"), "{a:[1,2.5,null]}");
            yield return Structured("Vector2", new Vector2(1.23456f, 2f), "{x:1.23456,y:2.0}");
            yield return Structured("Vector3", new Vector3(1f, 2f, 3f), "{x:1.0,y:2.0,z:3.0}");
            yield return Structured("Vector4", new Vector4(1f, 2f, 3f, 4f), "{x:1.0,y:2.0,z:3.0,w:4.0}");
            yield return Structured("Vector3Int", new Vector3Int(1, 2, 3), "{x:1,y:2,z:3}");
            yield return Structured(
                "Quaternion",
                Quaternion.identity,
                "{x:0.0,y:0.0,z:0.0,w:1.0,eulerAngles:{x:0.0,y:0.0,z:0.0}}");
            yield return Structured("Color", new Color(0.12345f, 0f, 0f, 1f), "{r:0.12345,g:0.0,b:0.0,a:1.0}");
            yield return Structured("Color32", new Color32(1, 2, 3, 4), "{r:1,g:2,b:3,a:4}");
            yield return Structured("Rect", new Rect(1f, 2f, 3f, 4f), "{x:1.0,y:2.0,width:3.0,height:4.0}");
            yield return Structured("RectInt", new RectInt(1, 2, 3, 4), "{x:1,y:2,width:3,height:4}");
            yield return Structured(
                "Bounds",
                new Bounds(Vector3.zero, Vector3.one),
                "{center:{x:0.0,y:0.0,z:0.0},size:{x:1.0,y:1.0,z:1.0}}");
            yield return Structured(
                "BoundsInt",
                new BoundsInt(1, 2, 3, 4, 5, 6),
                "{position:{x:1,y:2,z:3},size:{x:4,y:5,z:6}}");
            yield return Structured(
                "Matrix4x4",
                Matrix4x4.identity,
                "[[1.0,0.0,0.0,0.0],[0.0,1.0,0.0,0.0],[0.0,0.0,1.0,0.0],[0.0,0.0,0.0,1.0]]");
            yield return Structured(
                "Ray",
                new Ray(Vector3.zero, Vector3.up),
                "{origin:{x:0.0,y:0.0,z:0.0},direction:{x:0.0,y:1.0,z:0.0}}");
            yield return Structured(
                "Plane",
                new Plane(Vector3.up, 2f),
                "{normal:{x:0.0,y:1.0,z:0.0},distance:2.0}");
            yield return Structured(
                "groups",
                new[] { 1, 2, 3 }.GroupBy(i => i % 2 == 0 ? "even" : "odd"),
                "[{Key:'odd',Items:[1,3]},{Key:'even',Items:[2]}]");
            yield return Structured(
                "lookup",
                new[] { 1, 2 }.ToLookup(i => new Vector2Int(i, 0)),
                "[{Key:{x:1,y:0},Items:[1]},{Key:{x:2,y:0},Items:[2]}]");
            yield return Structured("sequence that also counts", new CountedBag(), "[1]");
            yield return Structured(
                "nested",
                new { items = new object[] { new Vector2Int(1, 2), new Dictionary<string, bool> { ["on"] = true } } },
                "{items:[{x:1,y:2},{on:true}]}");
        }

        /// <summary>
        /// Verifies a Unity object is its text at every level and is not enumerated, even where it is enumerable.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithUnityObjects_ReturnsTheirText()
        {
            GameObject player = CreateGameObject("Player");
            CreateGameObject("Child").transform.SetParent(player.transform);

            ExecutionResult alone = await RunAsync(player.transform);
            ExecutionResult nested = await RunAsync(new object[] { player, player.transform });

            Assert.That(alone.Result, Is.EqualTo("Player (UnityEngine.Transform)"));
            AssertJson(nested, "['Player (UnityEngine.GameObject)','Player (UnityEngine.Transform)']");
        }

        /// <summary>
        /// Verifies two Unity objects of the same name as dictionary keys both stay in the answer.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithDictionaryKeysOfTheSameText_KeepsEveryEntry()
        {
            Dictionary<GameObject, int> value = new()
            {
                [CreateGameObject("Same")] = 1,
                [CreateGameObject("Same")] = 2
            };

            ExecutionResult result = await RunAsync(value);

            AssertJson(
                result,
                "[{Key:'Same (UnityEngine.GameObject)',Value:1},{Key:'Same (UnityEngine.GameObject)',Value:2}]");
        }

        /// <summary>
        /// Verifies a destroyed Unity object inside a structure is rendered as null text instead of throwing.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithADestroyedUnityObject_DoesNotThrow()
        {
            GameObject destroyed = CreateGameObject("Destroyed");
            UnityEngine.Object.DestroyImmediate(destroyed);

            ExecutionResult result = await RunAsync(new { destroyed });

            Assert.That(result.Success, Is.True);
            AssertJson(result, "{destroyed:'null'}");
        }

        /// <summary>
        /// Verifies a serialized property is not opened: reading its value properties of other types logs errors.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithASerializedProperty_DoesNotOpenIt()
        {
            using SerializedObject serializedObject = new(CreateGameObject("Host").transform);

            ExecutionResult result = await RunAsync(serializedObject.FindProperty("m_LocalPosition"));

            Assert.That(result.Result, Is.EqualTo("UnityEditor.SerializedProperty"));
        }

        /// <summary>
        /// Verifies a property and a query that throw say so in place and leave the rest of the answer intact.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAPartThrows_ShowsItInPlace()
        {
            ExecutionResult result = await RunAsync(new object[] { new Failing(), new[] { 1, 0 }.Select(Reciprocal) });

            Assert.That(result.Success, Is.True);
            AssertJson(
                result,
                "[{Fine:1,Broken:'<threw InvalidOperationException: not ready>'},"
                + "[1,'<threw ArgumentException: zero>']]");
        }

        /// <summary>
        /// Verifies an object that contains itself ends at the repeated object, which is named in place.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithACycle_Ends()
        {
            Node parent = new() { Name = "parent" };
            parent.Children.Add(new Node { Name = "child", Parent = parent });

            ExecutionResult result = await RunAsync(parent);

            AssertJson(
                result,
                "{Name:'parent',Parent:null,Children:["
                + "{Name:'child',Parent:'<Node that contains this value>',Children:[]}]}");
            Assert.That(result.ResultOmitted, Is.Null);
        }

        /// <summary>
        /// Verifies a struct whose property returns the same type again is opened once and the omission is reported.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAStructThatReturnsItsOwnType_Ends()
        {
            ExecutionResult result = await RunAsync(new Amount { Value = 2 });

            AssertJson(result, "{Value:2,Negated:'<Amount in Amount: not opened>'}");
            Assert.That(result.ResultOmitted, Does.Contain("not opened"));
        }

        /// <summary>
        /// Verifies a chain of new objects stops at the depth limit and the omission is reported.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAnEndlessObjectChain_StopsAtTheDepthLimit()
        {
            ExecutionResult result = await RunAsync(new Chain());

            JToken deepest = (JToken)result.Result;
            int depth = 0;
            while (deepest is JObject current)
            {
                depth++;
                deepest = current["Next"];
            }

            Assert.That(depth, Is.EqualTo(10));
            Assert.That((string)deepest, Is.EqualTo("<Chain: not opened>"));
            Assert.That(result.ResultOmitted, Does.Contain("10 levels"));
        }

        /// <summary>
        /// Verifies an endless sequence is cut at the value limit, wherever it sits, and the omission is reported.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAnEndlessSequence_StopsAtTheValueLimit()
        {
            ExecutionResult result = await RunAsync(new { numbers = Count() });

            JArray numbers = (JArray)((JObject)result.Result)["numbers"];
            Assert.That(numbers.Count, Is.InRange(9000, 10000));
            Assert.That((int)numbers.Last, Is.EqualTo(numbers.Count - 1));
            Assert.That(result.ResultOmitted, Does.Contain("10000 values"));
        }

        /// <summary>
        /// Verifies a list or dictionary of the caller's own class stays one, and its members that are not shown are
        /// named.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithASequenceThatHasMembersOfItsOwn_NamesTheMissingMembers()
        {
            Inventory inventory = new() { "sword" };
            Prices prices = new() { ["sword"] = 5 };

            ExecutionResult result = await RunAsync(new { inventory, prices });

            AssertJson(result, "{inventory:['sword'],prices:{sword:5}}");
            Assert.That(result.ResultOmitted, Does.Contain("Inventory.Gold").And.Contain("Prices.Currency"));
            Assert.That(result.ResultOmitted, Does.Not.Contain("Count").And.Not.Contain("Capacity"));
        }

        /// <summary>
        /// Verifies a value is converted on the main thread even when the command ended on another thread, because
        /// the conversion reads Unity objects.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheCommandEndsOffTheMainThread_ConvertsOnTheMainThread()
        {
            ThreadProbe probe = new();

            Task<ExecutionResult> execution = RunCommandAsync(typeof(OffMainThreadCommand), probe);
            // Nothing blocks the main thread here, and a run that never ends fails instead of hanging the Editor.
            Task finished = await Task.WhenAny(execution, Task.Delay(TimeSpan.FromSeconds(5)));

            Assert.That(finished, Is.SameAs(execution), "The command did not finish in time.");
            ExecutionResult result = await execution;
            Assert.That(probe.CommandEndedOnMainThread, Is.False, "The command must end off the main thread.");
            AssertJson(result, "{ReadOnMainThread:true}");
        }

        /// <summary>
        /// Verifies tasks that still run are named instead of waited for: a task that needs the main thread would
        /// never end then.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithUnfinishedTasks_DoesNotWaitForThem()
        {
            // Ends by itself, so a conversion that does wait fails here instead of freezing the Editor.
            Task<int> task = Task.Delay(TimeSpan.FromSeconds(1)).ContinueWith(_ => 5, TaskScheduler.Default);

            ExecutionResult result = await RunAsync(new { task, valueTask = new ValueTask<int>(task) });

            AssertJson(result, "{task:'<Task: not finished>',valueTask:'<Task: not finished>'}");
        }

        /// <summary>
        /// Verifies numbers inside a structure do not follow the culture of the Editor.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithACommaDecimalCulture_KeepsJsonNumbers()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                ExecutionResult result = await RunAsync(new Dictionary<float, float> { [1.5f] = 2.5f });

                AssertJson(result, "{'1.5':2.5}");
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        private static TestCaseData Structured(string name, object value, string expectedJson)
        {
            return new TestCaseData(value, expectedJson).SetName("structured: " + name);
        }

        private static int Reciprocal(int value)
        {
            return value == 0 ? throw new ArgumentException("zero") : 1 / value;
        }

        private static IEnumerable<int> Count()
        {
            int value = 0;
            while (true)
            {
                yield return value++;
            }
        }

        private GameObject CreateGameObject(string name)
        {
            GameObject gameObject = new(name);
            _gameObjects.Add(gameObject);
            return gameObject;
        }

        private static Task<ExecutionResult> RunAsync(object value)
        {
            return RunCommandAsync(typeof(ReturnValueCommand), value);
        }

        private static async Task<ExecutionResult> RunCommandAsync(Type command, object value)
        {
            CommandRunnerUndoHooks hooks = new()
            {
                GetCurrentGroup = () => 0,
                CollapseUndoOperations = group => { },
                IncrementCurrentGroup = () => { }
            };
            CommandRunner runner = new(new CompiledCommandEntryPointResolver(), hooks);
            return await runner.ExecuteAsync(new DynamicExecutionContext
            {
                CompiledAssembly = new SingleCommandAssembly(command),
                Parameters = new Dictionary<string, object> { [ValueParameterName] = value },
                CancellationToken = CancellationToken.None
            });
        }

        private static void AssertJson(ExecutionResult result, string expectedJson)
        {
            Assert.That(result.Result, Is.InstanceOf<JToken>(), $"Result was: {result.Result}");
            JToken actual = (JToken)result.Result;
            // Written and read again, because the caller sees the text: a float keeps its own digits only there.
            JToken roundTripped = JToken.Parse(actual.ToString());
            Assert.That(JToken.DeepEquals(roundTripped, JToken.Parse(expectedJson)), Is.True, actual.ToString());
        }

        // Offers only the command under test, so the resolver finds no other entry point.
        private sealed class SingleCommandAssembly : Assembly
        {
            private readonly Type _command;

            public SingleCommandAssembly(Type command)
            {
                _command = command;
            }

            public override Type GetType(string name, bool throwOnError) => null;

            public override Type[] GetTypes() => new[] { _command };
        }

        private sealed class ReturnValueCommand
        {
            public Task<object> ExecuteAsync(Dictionary<string, object> parameters) =>
                Task.FromResult(parameters[ValueParameterName]);
        }

        private sealed class OffMainThreadCommand
        {
            public async Task<object> ExecuteAsync(Dictionary<string, object> parameters)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
                ThreadProbe probe = (ThreadProbe)parameters[ValueParameterName];
                probe.NoteEndOfCommand();
                return probe;
            }
        }

        /// <summary>
        /// Tells which thread the command ended on and, as a property the conversion reads, which one reads it.
        /// </summary>
        private sealed class ThreadProbe
        {
            internal bool? CommandEndedOnMainThread { get; private set; }

            public bool ReadOnMainThread => MainThreadSwitcher.IsMainThread;

            internal void NoteEndOfCommand()
            {
                CommandEndedOnMainThread = MainThreadSwitcher.IsMainThread;
            }
        }

        private sealed class Inventory : List<string>
        {
            public int Gold = 7;
        }

        private sealed class Prices : Dictionary<string, int>
        {
            public string Currency => "gold";
        }

        private sealed class CountedBag : IEnumerable<int>
        {
            public int Count => 1;

            public IEnumerator<int> GetEnumerator() => Enumerable.Repeat(1, 1).GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private class StatsBase
        {
            public string Inherited => "base";
        }

        private sealed class Stats : StatsBase
        {
            public static int Shared = 1;
            public int Level;
            private readonly int _hidden = 1;

            public int Doubled => Level * 2;

            public int WriteOnly
            {
                set => Level = value + _hidden;
            }

            public int this[int index] => index;
        }

        private sealed class Failing
        {
            public int Fine => 1;

            public int Broken => throw new InvalidOperationException("not ready");
        }

        private sealed class Node
        {
            public string Name;
            public Node Parent;
            public List<Node> Children = new();
        }

        private struct Amount
        {
            public int Value;

            public Amount Negated => new() { Value = -Value };
        }

        private sealed class Chain
        {
            public Chain Next => new();
        }

        private sealed class NamedCollection : IEnumerable<int>
        {
            public IEnumerator<int> GetEnumerator() => Enumerable.Empty<int>().GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public override string ToString() => "Inventory (3 items)";
        }
    }
}
