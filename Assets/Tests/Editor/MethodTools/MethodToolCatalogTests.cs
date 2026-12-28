using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which marked methods become tools, under which name, and what the author of the others is told.
    /// </summary>
    public sealed class MethodToolCatalogTests
    {
        /// <summary>
        /// Verifies a method that can work becomes a tool under its own name in kebab-case, without a warning.
        /// </summary>
        [Test]
        public void Create_WithAUsableMethod_MakesATool()
        {
            MethodToolCatalog catalog = Create(nameof(PlaceEnemies));

            Assert.That(NamesOf(catalog), Is.EqualTo(new[] { "place-enemies" }));
            Assert.That(catalog.Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies the name in the attribute wins over the method's own name.
        /// </summary>
        [Test]
        public void Create_WithANameInTheAttribute_UsesIt()
        {
            Assert.That(NamesOf(Create(nameof(NamedInTheAttribute))), Is.EqualTo(new[] { "method-tool-test" }));
        }

        /// <summary>
        /// Verifies words, acronyms, digits and underscores of a method name become the parts of a command name.
        /// </summary>
        [TestCase("PlaceEnemies", "place-enemies")]
        [TestCase("reset", "reset")]
        [TestCase("GetHTTPStatus", "get-http-status")]
        [TestCase("SetHP", "set-hp")]
        [TestCase("LoadLevel2Boss", "load-level2-boss")]
        [TestCase("Reset_All", "reset-all")]
        [TestCase("_Hidden_", "hidden")]
        public void ToToolName_SpellsTheMethodNameInKebabCase(string methodName, string expected)
        {
            Assert.That(MethodToolName.FromMethodName(methodName), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies a name is refused when it could not be typed as a command.
        /// </summary>
        [TestCase("place-enemies", true)]
        [TestCase("place_enemies.v2", true)]
        [TestCase("", false)]
        [TestCase("two words", false)]
        [TestCase("-dash", false)]
        [TestCase("<Main>g__Local|0_0", false)]
        public void CanBeTyped_RefusesWhatTheShellOrTheCliWouldTakeApart(string name, bool expected)
        {
            Assert.That(MethodToolName.CanBeTyped(name), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies a method that cannot work is left out with one warning that names it and says what to change.
        /// </summary>
        [TestCase(nameof(NotStatic), "Declare it static")]
        [TestCase(nameof(Generic), "generic")]
        [TestCase(nameof(ByReference), "'count' is passed by reference")]
        [TestCase(nameof(UnsupportedType), "'at' has the type Vector3")]
        [TestCase(nameof(UnsupportedListType), "'targets' has the type GameObject[]")]
        [TestCase(nameof(UsesAnOptionOfTheCli), "--project-path")]
        [TestCase(nameof(SameOptionTwice), "--max-count")]
        [TestCase(nameof(Coroutine), "Return a Task")]
        [TestCase(nameof(OtherAwaitable), "Return Task")]
        [TestCase(nameof(AsyncVoid), "Declare it async Task")]
        [TestCase(nameof(ReturnsAReference), "returns by reference")]
        [TestCase(nameof(ReturnsASpan), "returns Span")]
        [TestCase(nameof(List), "'list'")]
        [TestCase(nameof(GetVersion), "'get-version'")]
        [TestCase(nameof(GetEditorStatus), "'get-editor-status'")]
        [TestCase(nameof(PausePoint), "'pause-point'")]
        public void Create_WithAMethodThatCannotWork_WarnsOnceAndLeavesItOut(string method, string expected)
        {
            MethodToolCatalog catalog = Create(method, nameof(PlaceEnemies));

            Assert.That(NamesOf(catalog), Is.EqualTo(new[] { "place-enemies" }));
            Assert.That(catalog.Warnings.Count, Is.EqualTo(1));
            Assert.That(catalog.Warnings[0], Does.Contain($"{nameof(MethodToolCatalogTests)}.{method}(").And.Contain(expected));
        }

        /// <summary>
        /// Verifies a collection that no typed value could fill is refused, whatever makes it so: its elements, its keys,
        /// its dimensions or its own type.
        /// </summary>
        [TestCase(typeof(Vector3[]))]
        [TestCase(typeof(byte[]))]
        [TestCase(typeof(int[,]))]
        [TestCase(typeof(CancellationToken[]))]
        [TestCase(typeof(List<IDisposable>))]
        [TestCase(typeof(List<List<Action>>))]
        [TestCase(typeof(Dictionary<Vector3, string>))]
        [TestCase(typeof(Dictionary<int[], string>))]
        [TestCase(typeof(Dictionary<string, Action>))]
        [TestCase(typeof(IDictionary<string, int>))]
        [TestCase(typeof(NamedObjects))]
        public void FindProblems_WithACollectionThatCannotBeTyped_NamesTheParameter(Type type)
        {
            MethodInfo method = MethodOf(nameof(Take)).MakeGenericMethod(type);

            Assert.That(MethodToolRules.FindProblems(method).Single(), Does.Contain("'value'").And.Contain("cannot hold"));
        }

        /// <summary>
        /// Verifies the token of the call may have any name, because it is not an option.
        /// </summary>
        [Test]
        public void Create_WithATokenNamedLikeAnOption_MakesATool()
        {
            Assert.That(Create(nameof(NamesTheTokenLikeAnOption)).Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies a warning names the method with the types of its parameters, which tells overloads apart.
        /// </summary>
        [TestCase(nameof(ByReference), "MethodToolCatalogTests.ByReference(ref Int32) ")]
        [TestCase(nameof(SeveralProblems), "MethodToolCatalogTests.SeveralProblems(Vector3, List<GameObject>) ")]
        public void Create_WithAMethodThatCannotWork_NamesItWithItsParameters(string method, string expected)
        {
            Assert.That(Create(method).Warnings.Single(), Does.Contain(expected));
        }

        /// <summary>
        /// Verifies everything that is wrong with a method is in its one warning, so that one round of changes is
        /// enough.
        /// </summary>
        [Test]
        public void Create_WithSeveralProblems_NamesThemAllInOneWarning()
        {
            MethodToolCatalog catalog = Create(nameof(SeveralProblems));

            Assert.That(catalog.Warnings.Count, Is.EqualTo(1));
            Assert.That(
                catalog.Warnings[0],
                Does.Contain("Declare it static").And.Contain("'at'").And.Contain("'found'").And.Contain("async Task"));
        }

        /// <summary>
        /// Verifies a name that a tool class already has stays with the class, and the warning says where it is.
        /// </summary>
        [Test]
        public void Create_WhenAToolClassHasTheName_KeepsTheClass()
        {
            MethodToolCatalog catalog = MethodToolCatalog.Create(
                new[] { MethodOf(nameof(PlaceEnemies)) },
                new IUnityCliLoopTool[] { new PlaceEnemiesTool() });

            Assert.That(catalog.Tools, Is.Empty);
            Assert.That(catalog.Warnings.Single(), Does.Contain(nameof(PlaceEnemiesTool)).And.Contain("Name"));
        }

        /// <summary>
        /// Verifies of two methods with one name the same one becomes the tool every time, in whatever order Unity
        /// lists them.
        /// </summary>
        [Test]
        public void Create_WhenTwoMethodsHaveOneName_AlwaysKeepsTheSameOne()
        {
            MethodInfo first = MethodOf(nameof(PlaceEnemies));
            MethodInfo second = MethodOf(nameof(Place_Enemies));

            foreach (MethodInfo[] order in new[] { new[] { first, second }, new[] { second, first } })
            {
                MethodToolCatalog catalog = MethodToolCatalog.Create(order, Array.Empty<IUnityCliLoopTool>());

                Assert.That(((MethodTool)catalog.Tools.Single()).Declaration, Is.EqualTo(first));
                Assert.That(
                    catalog.Warnings.Single(),
                    Does.Contain($".{nameof(Place_Enemies)}(").And.Contain($".{nameof(PlaceEnemies)}("));
            }
        }

        private static string PlaceEnemies(int count = 5)
        {
            return count + " enemies placed";
        }

        private static void Place_Enemies()
        {
        }

        // Development-only, because the attribute also makes a live tool of it in the development project.
        [UnityCliLoopTool(Name = "method-tool-test", DisplayDevelopmentOnly = true)]
        private static void NamedInTheAttribute()
        {
        }

        private void NotStatic()
        {
        }

        private static void Generic<T>()
        {
        }

        private static void ByReference(ref int count)
        {
        }

        private static void UnsupportedType(Vector3 at)
        {
        }

        private static void UnsupportedListType(GameObject[] targets)
        {
        }

        private static void UsesAnOptionOfTheCli(string projectPath)
        {
        }

        private static void SameOptionTwice(int maxCount, int MaxCount)
        {
        }

        private static IEnumerator Coroutine()
        {
            yield break;
        }

        private static ValueTask<int> OtherAwaitable()
        {
            return new ValueTask<int>(1);
        }

        private static async void AsyncVoid()
        {
            await Task.Yield();
        }

        private static readonly int[] Numbers = { 1 };

        private static ref int ReturnsAReference()
        {
            return ref Numbers[0];
        }

        private static Span<int> ReturnsASpan()
        {
            return Numbers;
        }

        private static void List()
        {
        }

        private static void GetVersion()
        {
        }

        private static void GetEditorStatus()
        {
        }

        private static void PausePoint()
        {
        }

        private static void Take<T>(T value)
        {
        }

        private static void NamesTheTokenLikeAnOption(string token, CancellationToken Token)
        {
        }

        private sealed class NamedObjects : Dictionary<string, GameObject>
        {
        }

        private async void SeveralProblems(Vector3 at, List<GameObject> found)
        {
            await Task.Yield();
        }

        private static MethodInfo MethodOf(string name)
        {
            return typeof(MethodToolCatalogTests).GetMethod(
                name,
                BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
        }

        private static MethodToolCatalog Create(params string[] methods)
        {
            return MethodToolCatalog.Create(methods.Select(MethodOf), Array.Empty<IUnityCliLoopTool>());
        }

        private static string[] NamesOf(MethodToolCatalog catalog)
        {
            return catalog.Tools.Select(tool => tool.ToolName).ToArray();
        }

        private sealed class PlaceEnemiesTool : IUnityCliLoopTool
        {
            public string ToolName => "place-enemies";
            public ToolParameterSchema ParameterSchema { get; } = new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(null);
            }
        }
    }
}
