using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Verifies that source lines are measured in the code that really runs when a hot reload replaced it.
    /// </summary>
    public class HotReloadLineTimingTests
    {
        private const string CompiledStatement = "_total += i;";

        // The edit adds a line above, so the numbers of the compiled lines would point at the wrong ones.
        private const string ReloadedStatement = "int slow = i + 10;\n_total += slow; System.Threading.Thread.Sleep(5);";

        private const int Count = 3;
        private const int CompiledTotal = 3;
        private const int ReloadedTotal = 33;

        private HotReloadDomainTestScope _scope;
        private HotReloadLineTimingFixture _fixture;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            _fixture = new HotReloadLineTimingFixture();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
        }

        /// <summary>
        /// Verifies the lines of the reloaded code are measured, for code that was copied into the method and for code
        /// that lives beside it, and that the reload stays active afterwards.
        /// </summary>
        [TestCase(nameof(HotReloadLineTimingFixture.AddUp))]
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInLambda))]
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInCoroutine))]
        public async Task Stop_AfterAReload_ListsTheLinesOfTheNewCode(string methodName)
        {
            int slowLine = await ReloadAsync(methodName, ReloadedStatement) + 1;

            using LineTimingSession session = Start(methodName);
            Run(methodName);
            LineTimingReport report = session.Stop();

            Assert.That(_fixture.Total, Is.EqualTo(ReloadedTotal));
            Assert.That(report.Lines[0].Line, Is.EqualTo(slowLine));
            Assert.That(report.Lines[0].Runs, Is.EqualTo(Count));
            Assert.That(report.Lines[0].Milliseconds, Is.GreaterThan(Count * 5d * 0.9d));
            Run(methodName);
            Assert.That(_fixture.Total, Is.EqualTo(2 * ReloadedTotal));
        }

        /// <summary>
        /// Verifies a reload during the measurement takes effect, that the report says its numbers are of the old code, and
        /// that the reload stays active afterwards.
        /// </summary>
        [TestCase(nameof(HotReloadLineTimingFixture.AddUp))]
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInLambda))]
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInCoroutine))]
        public async Task Stop_AfterAReloadDuringTheMeasurement_SaysThatTheCodeChanged(string methodName)
        {
            using LineTimingSession session = Start(methodName);
            Run(methodName);
            await ReloadAsync(methodName, ReloadedStatement);
            Run(methodName);
            LineTimingReport report = session.Stop();

            Assert.That(_fixture.Total, Is.EqualTo(CompiledTotal + ReloadedTotal));
            Assert.That(report.Lines.Max(line => line.Runs), Is.EqualTo(Count + 1));
            Assert.That(report.Note, Does.Contain("Some of its code changed during the measurement"));
            Run(methodName);
            Assert.That(_fixture.Total, Is.EqualTo(CompiledTotal + (2 * ReloadedTotal)));
        }

        /// <summary>
        /// Verifies a second reload during the measurement is noticed too, when only a value in the code changes.
        /// </summary>
        [Test]
        public async Task Stop_AfterASecondReloadOfTheSameShape_SaysThatTheCodeChanged()
        {
            const string methodName = nameof(HotReloadLineTimingFixture.AddUp);
            await ReloadAsync(methodName, "_total += i + 10;");

            using LineTimingSession session = Start(methodName);
            await ReloadAsync(methodName, "_total += i + 20;");
            Run(methodName);
            LineTimingReport report = session.Stop();

            Assert.That(_fixture.Total, Is.EqualTo(CompiledTotal + (Count * 20)));
            Assert.That(report.Note, Does.Contain("Some of its code changed during the measurement"));
        }

        /// <summary>
        /// Verifies a coroutine that was running before the reload is explained, because it goes on with its old code.
        /// </summary>
        [Test]
        public async Task Stop_WhenACoroutineRanBeforeTheReload_SaysToStartItAgain()
        {
            const string methodName = nameof(HotReloadLineTimingFixture.AddUpInCoroutine);
            IEnumerator coroutine = _fixture.AddUpInCoroutine(Count);
            coroutine.MoveNext();
            await ReloadAsync(methodName, ReloadedStatement);

            using LineTimingSession session = Start(methodName);
            coroutine.MoveNext();
            LineTimingReport report = session.Stop();

            Assert.That(report.Calls, Is.Zero);
            Assert.That(report.Note, Does.Contain("Start it again"));
        }

        /// <summary>
        /// Verifies the profile command names reloaded code that lives beside its method after that method. The names are
        /// made in the worker, which shares no code with that command, so only a real reload shows that they still fit.
        /// </summary>
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInLambda))]
        [TestCase(nameof(HotReloadLineTimingFixture.AddUpInCoroutine))]
        public async Task ScriptMethodName_OfReloadedCode_IsTheNameInTheSource(string methodName)
        {
            HashSet<Assembly> before = new HashSet<Assembly>(AppDomain.CurrentDomain.GetAssemblies());
            await ReloadAsync(methodName, ReloadedStatement);

            List<string> names = AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => !before.Contains(assembly))
                .SelectMany(assembly => assembly.GetTypes())
                .Where(type => type.FullName.Contains(nameof(HotReloadLineTimingFixture)))
                .SelectMany(type => type.GetMethods(
                    BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(method => method.Name.Contains(methodName) || method.DeclaringType.Name.Contains(methodName))
                .Select(method => ScriptMethodName.FromMethod(method).Display)
                .Distinct()
                .ToList();

            Assert.That(names, Is.EqualTo(new[] { $"{typeof(HotReloadLineTimingFixture).FullName}.{methodName}()" }));
        }

        private static LineTimingSession Start(string methodName)
        {
            LineTimingStart start = LineTimingSession.Start($"{nameof(HotReloadLineTimingFixture)}.{methodName}");
            Assert.That(start.Refusal, Is.Null);
            return start.Session;
        }

        private void Run(string methodName)
        {
            object result = typeof(HotReloadLineTimingFixture).GetMethod(methodName).Invoke(_fixture, new object[] { Count });
            if (result is not IEnumerator coroutine)
            {
                return;
            }

            while (coroutine.MoveNext())
            {
            }
        }

        // Replaces the statement in one method and returns the line the new code begins in.
        private static async Task<int> ReloadAsync(string methodName, string statement)
        {
            string fixturePath = Path.GetFullPath(Path.Combine(
                Application.dataPath, "Tests", "Editor", "HotReload", "HotReloadLineTimingFixture.cs"));
            string source = File.ReadAllText(fixturePath);
            int start = source.IndexOf(
                CompiledStatement,
                source.IndexOf($" {methodName}(", StringComparison.Ordinal),
                StringComparison.Ordinal);
            string edited = source.Remove(start, CompiledStatement.Length).Insert(start, statement);

            string directory = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", HotReloadConstants.TestSourcesRelativeDirectory));
            Directory.CreateDirectory(directory);
            string editedPath = Path.Combine(directory, "LineTimingFixture.cs");
            File.WriteAllText(editedPath, edited);
            HotReloadOrchestratorResult reload = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                editedPath,
                CancellationToken.None);

            IEnumerable<HotReloadMethodOutcomeKind> outcomes = reload.Methods.Select(outcome => outcome.Kind);
            Assert.That(outcomes, Is.EqualTo(new[] { HotReloadMethodOutcomeKind.Patched }), "Precondition: one method is patched.");
            return source.Take(start).Count(character => character == '\n') + 1;
        }
    }
}
