using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a call of the CLI becomes a call of the method, and what comes back.
    /// </summary>
    public sealed class MethodToolCallTests
    {
        // Static, because a tool method is: it has nowhere else to leave a trace that it ran.
        private static readonly List<string> Runs = new();

        [SetUp]
        public void SetUp()
        {
            Runs.Clear();
        }

        /// <summary>
        /// Verifies every kind of option reaches its parameter in the form the CLI sends it: a list typed with commas
        /// arrives as texts, and an enum value may have any casing.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithOptions_HandsThemToTheMethod()
        {
            JObject answer = await CallAsync(
                nameof(Echo),
                "{name:'a',count:3,big:9007199254740993,scale:0.1,price:0.1,on:true,off:false,pace:'fast',"
                + "ids:['1','2'],paces:['SLOW'],weights:{x:0.5}}");

            Assert.That(
                (string)answer["Result"],
                Is.EqualTo("a|3|9007199254740993|0.1|0.1|True|False|Fast|1,2|Slow|x=0.5"));
        }

        /// <summary>
        /// Verifies every type that a parameter may have also gets its value.
        /// </summary>
        [TestCase(typeof(string), "\"a\"")]
        [TestCase(typeof(bool?), "true")]
        [TestCase(typeof(decimal), "0.5")]
        [TestCase(typeof(Pace?), "\"Slow\"")]
        [TestCase(typeof(long[]), "[9223372036854775807,-9007199254740993]")]
        [TestCase(typeof(double?[]), "[0.1,null]")]
        [TestCase(typeof(int[][]), "[[1,2],[]]")]
        [TestCase(typeof(List<List<string>>), "[[\"a\"],[\"b\"]]")]
        [TestCase(typeof(Dictionary<string, long>), "{\"a\":9007199254740993}")]
        [TestCase(typeof(Dictionary<int, bool>), "{\"1\":true}")]
        [TestCase(typeof(Dictionary<int?, bool>), "{\"1\":true}")]
        [TestCase(typeof(Dictionary<Pace, List<int>>), "{\"Slow\":[1]}")]
        public async Task ExecuteAsync_WithATypeThatIsNotRefused_HandsTheValueOver(Type type, string json)
        {
            MethodInfo method = MethodOf(nameof(Describe)).MakeGenericMethod(type);
            Assert.That(MethodToolRules.FindProblems(method), Is.Empty);

            JObject answer = await ReadAnswerAsync(Start(method, $"{{value:{json}}}", CancellationToken.None));

            Assert.That((string)answer["Result"], Is.EqualTo($"{MethodToolRules.Describe(type)} {json}"));
        }

        /// <summary>
        /// Verifies a decimal keeps digits that neither a long nor a double could hold.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithADecimalOfManyDigits_KeepsThem()
        {
            JObject answer = await CallAsync(nameof(Echo), "{name:'a',price:79228162514264337593543950335}");

            Assert.That((string)answer["Result"], Does.Contain("|79228162514264337593543950335|"));
        }

        /// <summary>
        /// Verifies options that are not given take the defaults written in C#.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithoutOptions_UsesTheDefaults()
        {
            JObject answer = await CallAsync(nameof(Echo), "{name:'a'}");

            Assert.That((string)answer["Result"], Is.EqualTo("a|5|-1|1.5|2.5|False|True|Slow|||"));
        }

        /// <summary>
        /// Verifies a list declared with params is empty instead of null when it is not given, as in C#.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithoutAParamsList_HandsOverAnEmptyOne()
        {
            JObject answer = await CallAsync(nameof(CountNames), null);

            Assert.That((int)answer["Result"], Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a call without its required options is refused before the method runs, with every missing option
        /// named as the CLI spells it.
        /// </summary>
        [TestCase(null)]
        [TestCase("{}")]
        [TestCase("{other:1}")]
        public async Task ExecuteAsync_WithoutRequiredOptions_NamesThemAndDoesNotRun(string call)
        {
            Exception exception = await CatchAsync(nameof(NeedsTwo), call);

            Assert.That(exception, Is.InstanceOf<UnityCliLoopToolParameterValidationException>());
            Assert.That(exception.Message, Does.Contain("call-test").And.Contain("--max-count").And.Contain("--name"));
            Assert.That(Runs, Is.Empty);
        }

        /// <summary>
        /// Verifies a value that does not fit is refused before the method runs, with the option named: a whole number
        /// is not rounded, and null does not become 0.
        /// </summary>
        [TestCase("{maxCount:2.5,name:'a'}", "--max-count", "2.5")]
        [TestCase("{maxCount:99999999999,name:'a'}", "--max-count", "99999999999")]
        [TestCase("{maxCount:'many',name:'a'}", "--max-count", "many")]
        [TestCase("{maxCount:null,name:'a'}", "--max-count", "Null")]
        [TestCase("{maxCount:1,name:'a',scale:null}", "--scale", "null")]
        [TestCase("{maxCount:1,name:'a',pace:'medium'}", "--pace", "Slow, Fast")]
        [TestCase("{maxCount:1,name:'a',ids:['1','x']}", "--ids", "x")]
        [TestCase("{maxCount:1,name:'a',ids:[1.5]}", "--ids", "1.5")]
        public async Task ExecuteAsync_WithAValueThatDoesNotFit_NamesTheOptionAndDoesNotRun(
            string call,
            string option,
            string reason)
        {
            Exception exception = await CatchAsync(nameof(NeedsTwo), call);

            Assert.That(exception, Is.InstanceOf<UnityCliLoopToolParameterValidationException>());
            Assert.That(exception.Message, Does.Contain(option).And.Contain(reason));
            Assert.That(Runs, Is.Empty);
        }

        /// <summary>
        /// Verifies a call whose parameters are not an object is refused instead of run with defaults.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheParametersAreNoObject_Refuses()
        {
            Exception exception = await CatchAsync(nameof(CountNames), "[1]");

            Assert.That(exception, Is.InstanceOf<UnityCliLoopToolParameterValidationException>());
        }

        /// <summary>
        /// Verifies the returned value is real JSON under Result, also when the method returns it later.
        /// </summary>
        [TestCase(nameof(ReturnNumber), "{\"Result\":7,\"Success\":true}")]
        [TestCase(nameof(ReturnStructure), "{\"Result\":{\"at\":{\"x\":1.0,\"y\":2.0,\"z\":3.0}},\"Success\":true}")]
        [TestCase(nameof(ReturnNull), "{\"Result\":null,\"Success\":true}")]
        [TestCase(nameof(ReturnNumberLater), "{\"Result\":7,\"Success\":true}")]
        [TestCase(nameof(ReturnNothing), "{\"Success\":true}")]
        [TestCase(nameof(ReturnNothingLater), "{\"Success\":true}")]
        public async Task ExecuteAsync_AnswersWithTheReturnedValue(string method, string expectedJson)
        {
            JObject answer = await CallAsync(method, null);

            Assert.That(answer.ToString(Formatting.None), Is.EqualTo(expectedJson));
            Assert.That(Runs, Is.EqualTo(new[] { method }));
        }

        /// <summary>
        /// Verifies a value beyond the limits says what was left out.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheValueIsCut_SaysWhatWasLeftOut()
        {
            JObject answer = await CallAsync(nameof(ReturnEndless), null);

            Assert.That((string)answer["ResultOmitted"], Does.Contain("Left out of Result"));
        }

        /// <summary>
        /// Verifies the value is read on the main thread even when the method ended on another one.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheMethodEndsOffTheMainThread_ReadsTheValueOnTheMainThread()
        {
            JObject answer = await CallAsync(nameof(ReturnProbeFromAnotherThread), null);

            Assert.That((bool)answer["Result"]["EndedOnMainThread"], Is.False);
            Assert.That((bool)answer["Result"]["ReadOnMainThread"], Is.True);
        }

        /// <summary>
        /// Verifies the caller sees what the method threw, not the wrapper that reflection adds.
        /// </summary>
        [TestCase(nameof(Throw))]
        [TestCase(nameof(ThrowLater))]
        public async Task ExecuteAsync_WhenTheMethodThrows_PassesTheExceptionOn(string method)
        {
            Exception exception = await CatchAsync(method, null);

            Assert.That(exception, Is.InstanceOf<ArgumentException>());
            Assert.That(exception.Message, Is.EqualTo("No enemy prefab."));
            Assert.That(exception.StackTrace, Does.Contain(nameof(Throw)));
        }

        /// <summary>
        /// Verifies the token of the call reaches the method, and a method that heeds it ends as cancelled.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheCallIsCancelled_EndsAsCancelled()
        {
            Exception exception = await CatchAsync(nameof(StopWhenCancelled), null, new CancellationToken(true));

            Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
            Assert.That(Runs, Is.EqualTo(new[] { nameof(StopWhenCancelled) }));
        }

        /// <summary>
        /// Verifies a call that is cancelled while its method ends on another thread does not wait for the main thread,
        /// which may be stuck, to read a value that nobody waits for.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenCancelledBeforeTheValueIsRead_EndsAsCancelled()
        {
            using CancellationTokenSource cancellation = new();
            Task<UnityCliLoopToolResponse> execution =
                Start(MethodOf(nameof(EndOnAnotherThreadWhenCancelled)), null, cancellation.Token);
            cancellation.Cancel();
            await FinishAsync(execution);

            Assert.That(execution.IsCanceled, Is.True);
        }

        /// <summary>
        /// Verifies a method that gives up on its own fails like any other: as cancelled, the caller, who still waits,
        /// would get no answer.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheMethodCancelsItself_FailsInsteadOfEndingAsCancelled()
        {
            Exception exception = await CatchAsync(nameof(GiveUp), null);

            Assert.That(exception, Is.InstanceOf<InvalidOperationException>());
            Assert.That(exception.Message, Does.Contain("The download took too long."));
            Assert.That(exception.InnerException, Is.InstanceOf<OperationCanceledException>());
        }

        private enum Pace
        {
            Slow = 10,
            Fast = 20
        }

        private static string Echo(
            string name,
            int count = 5,
            long big = -1,
            float scale = 1.5f,
            decimal price = 2.5m,
            bool on = false,
            bool off = true,
            Pace pace = Pace.Slow,
            int[] ids = null,
            List<Pace> paces = null,
            Dictionary<string, float> weights = null)
        {
            object[] single = { name, count, big, scale, price, on, off, pace };
            return FormattableString.Invariant(
                $"{string.Join("|", single.Select(value => FormattableString.Invariant($"{value}")))}|{Join(ids)}|{Join(paces)}|{Join(weights?.Select(pair => FormattableString.Invariant($"{pair.Key}={pair.Value}")))}");
        }

        private static string Join<T>(IEnumerable<T> values)
        {
            return values == null ? string.Empty : string.Join(",", values);
        }

        // The type is part of the answer, because a value of another type could look the same.
        private static string Describe<T>(T value)
        {
            JsonSerializerSettings namesOfEnums = new() { Converters = { new CaseInsensitiveStringEnumConverter() } };
            return $"{MethodToolRules.Describe(typeof(T))} {JsonConvert.SerializeObject(value, namesOfEnums)}";
        }

        private static int CountNames(params string[] names)
        {
            return names.Length;
        }

        private static void NeedsTwo(
            int maxCount,
            string name,
            float scale = 1f,
            Pace pace = Pace.Slow,
            int[] ids = null)
        {
            Runs.Add(nameof(NeedsTwo));
        }

        private static int ReturnNumber()
        {
            Runs.Add(nameof(ReturnNumber));
            return 7;
        }

        private static object ReturnStructure()
        {
            Runs.Add(nameof(ReturnStructure));
            return new { at = new Vector3(1f, 2f, 3f) };
        }

        private static string ReturnNull()
        {
            Runs.Add(nameof(ReturnNull));
            return null;
        }

        private static async Task<int> ReturnNumberLater()
        {
            await Task.Yield();
            Runs.Add(nameof(ReturnNumberLater));
            return 7;
        }

        private static void ReturnNothing()
        {
            Runs.Add(nameof(ReturnNothing));
        }

        private static async Task ReturnNothingLater()
        {
            await Task.Yield();
            Runs.Add(nameof(ReturnNothingLater));
        }

        private static IEnumerable<int> ReturnEndless()
        {
            while (true)
            {
                yield return 1;
            }
        }

        private static async Task<ThreadProbe> ReturnProbeFromAnotherThread()
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
            return new ThreadProbe(MainThreadSwitcher.IsMainThread);
        }

        private static void Throw()
        {
            throw new ArgumentException("No enemy prefab.");
        }

        private static async Task ThrowLater()
        {
            await Task.Yield();
            Throw();
        }

        private static void StopWhenCancelled(CancellationToken ct)
        {
            Runs.Add(nameof(StopWhenCancelled));
            ct.ThrowIfCancellationRequested();
        }

        private static async Task<int> EndOnAnotherThreadWhenCancelled(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
            return 1;
        }

        private static void GiveUp()
        {
            throw new OperationCanceledException("The download took too long.");
        }

        private sealed class ThreadProbe
        {
            internal ThreadProbe(bool endedOnMainThread)
            {
                EndedOnMainThread = endedOnMainThread;
            }

            public bool EndedOnMainThread { get; }

            public bool ReadOnMainThread => MainThreadSwitcher.IsMainThread;
        }

        private static Task<JObject> CallAsync(string method, string call)
        {
            return ReadAnswerAsync(Start(MethodOf(method), call, CancellationToken.None));
        }

        // Gives the answer as the CLI gets it.
        private static async Task<JObject> ReadAnswerAsync(Task<UnityCliLoopToolResponse> execution)
        {
            await FinishAsync(execution);
            // The test runner takes a test that ends as cancelled for a passed one.
            Assert.That(execution.IsCanceled, Is.False);
            UnityCliLoopToolResponse response = await execution;
            return JObject.Parse(JsonConvert.SerializeObject(response, UnityCliLoopJsonResponseSerializerSettings.Settings));
        }

        private static async Task<Exception> CatchAsync(string method, string call, CancellationToken ct = default)
        {
            Task<UnityCliLoopToolResponse> execution = Start(MethodOf(method), call, ct);
            await FinishAsync(execution);
            try
            {
                await execution;
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }

        private static Task<UnityCliLoopToolResponse> Start(MethodInfo method, string call, CancellationToken ct)
        {
            return new MethodTool("call-test", method).ExecuteAsync(call == null ? null : JToken.Parse(call), ct);
        }

        private static MethodInfo MethodOf(string name)
        {
            return typeof(MethodToolCallTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
        }

        // Nothing here blocks the main thread, and a call that never ends fails instead of hanging the Editor.
        private static async Task FinishAsync(Task execution)
        {
            Task finished = await Task.WhenAny(execution, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.That(finished, Is.SameAs(execution), "The call did not finish in time.");
        }
    }
}
