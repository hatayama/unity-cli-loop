using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the names the Profiler writes become the names C# source uses, against types of this assembly.
    /// </summary>
    public class ProfileMethodNameTests
    {
        private const string ThisAssembly = "UnityCLILoop.Tests.Editor.dll!";
        private const string ThisNamespace = "io.github.hatayama.UnityCliLoop.Tests.Editor";
        private const string ThisClass = ThisNamespace + "." + nameof(ProfileMethodNameTests);

        /// <summary>
        /// Verifies namespaces, coroutines, nested types (written by the Profiler without their outer types), generic types
        /// and the bodies the compiler moves into types of its own.
        /// </summary>
        [TestCase("::Spiker.Update() [Invoke]", "Spiker.Update()")]
        [TestCase("Game.Enemies::Spawner.Update() [Invoke]", "Game.Enemies.Spawner.Update()")]
        [TestCase("Game.Enemies::Spawner.Walk() [Coroutine: MoveNext] [Invoke]", "Game.Enemies.Spawner.Walk()")]
        [TestCase("::ProfileNested.Tick() [Invoke]", ThisClass + ".ProfileNested.Tick()")]
        [TestCase("::ProfileGeneric`1.Tick() [Invoke]", ThisClass + ".ProfileGeneric<T>.Tick()")]
        [TestCase("::ProfileInner`1.Tick() [Invoke]", ThisClass + ".ProfileGeneric<T>.ProfileInner<U>.Tick()")]
        [TestCase("::ProfileNested..ctor() [Invoke]", ThisClass + ".ProfileNested..ctor()")]
        [TestCase("Game::Pool`2.Tick() [Invoke]", "Game.Pool.Tick()")]
        public void FromMarker_WritesTheNameAsCSharpDoes(string marker, string expected)
        {
            ScriptMethodName name = ScriptMethodName.FromMarker(ThisAssembly + marker, new ProjectCode(ProjectSources.Read()));

            Assert.That(name.Display, Is.EqualTo(expected));
            Assert.That(name.AssemblyName, Is.EqualTo("UnityCLILoop.Tests.Editor"));
        }

        /// <summary>
        /// Verifies code that a hot reload put into a type of its own is named after the method the project has, and that a
        /// method of the project that only looks like it keeps its name.
        /// </summary>
        [TestCase("UloopHotReloadGlobalShim::Spiker_UloopHotReloadShims_0.Rebuild__shim2()", "Spiker.Rebuild()")]
        [TestCase("Game::Spiker_UloopHotReloadShims_12.Rebuild__shim0()", "Game.Spiker.Rebuild()")]
        [TestCase("Game::Spiker.Rebuild__shim0()", "Game.Spiker.Rebuild__shim0()")]
        public void FromMarker_NamesReloadedCodeAfterItsMethod(string marker, string expected)
        {
            ScriptMethodName name = ScriptMethodName.FromMarker(ThisAssembly + marker, new ProjectCode(ProjectSources.Read()));

            Assert.That(name.Display, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies the body of an iterator or an async method, which Deep Profile records under a generated type, is named
        /// after the method in the source.
        /// </summary>
        [TestCase(nameof(ProfileNested.Walk))]
        [TestCase(nameof(ProfileNested.RunAsync))]
        public void FromMarker_NamesGeneratedBodiesAfterTheirMethod(string method)
        {
            string generatedType = System.Array.Find(
                typeof(ProfileNested).GetNestedTypes(System.Reflection.BindingFlags.NonPublic),
                type => type.Name.StartsWith("<" + method + ">")).Name;

            ScriptMethodName name = ScriptMethodName.FromMarker(
                $"{ThisAssembly}::{generatedType}.MoveNext()", new ProjectCode(ProjectSources.Read()));

            Assert.That(name.Display, Is.EqualTo($"{ThisClass}.ProfileNested.{method}()"));
        }

        /// <summary>
        /// Verifies a loaded method gets the name its marker gets, also the body of an iterator, and that a type whose name
        /// two types share is named in full, because here it is known.
        /// </summary>
        [Test]
        public void FromMethod_WritesTheNameOfTheMethodInTheSource()
        {
            const System.Reflection.BindingFlags members =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Type iterator = System.Array.Find(
                typeof(ProfileNested).GetNestedTypes(System.Reflection.BindingFlags.NonPublic),
                type => type.Name.StartsWith("<" + nameof(ProfileNested.Walk) + ">"));

            string[] names =
            {
                ScriptMethodName.FromMethod(typeof(ProfileInnerOfInt).GetMethod("Tick", members)).Display,
                ScriptMethodName.FromMethod(iterator.GetMethod("MoveNext", members)).Display,
                ScriptMethodName.FromMethod(typeof(FirstOwner.ProfileTwin).GetMethod("Tick", members)).Display
            };

            Assert.That(names, Is.EqualTo(new[]
            {
                ThisClass + ".ProfileInnerOfInt.Tick()",
                ThisClass + ".ProfileNested.Walk()",
                ThisClass + ".FirstOwner.ProfileTwin.Tick()"
            }));
        }

        /// <summary>
        /// Verifies a nested type whose name two types share is not guessed.
        /// </summary>
        [Test]
        public void FromMarker_WhenTwoTypesFit_KeepsTheShortName()
        {
            ScriptMethodName name = ScriptMethodName.FromMarker(
                ThisAssembly + "::ProfileTwin.Tick() [Invoke]", new ProjectCode(ProjectSources.Read()));

            Assert.That(name.Display, Is.EqualTo("ProfileTwin.Tick()"));
        }

        /// <summary>
        /// Verifies the name for --lines has the namespace and the outer types and leaves out type parameters and parentheses.
        /// </summary>
        [Test]
        public void Target_IsTheFullNameWithoutTypeParameters()
        {
            ScriptMethodName name = ScriptMethodName.FromMarker(
                ThisAssembly + "::ProfileInner`1.Tick() [Invoke]", new ProjectCode(ProjectSources.Read()));

            Assert.That(name.Target, Is.EqualTo(ThisClass + ".ProfileGeneric.ProfileInner.Tick"));
        }

        private sealed class ProfileNested
        {
            internal void Tick()
            {
            }

            internal IEnumerator Walk()
            {
                yield return null;
            }

            internal async Task RunAsync()
            {
                await Task.Yield();
            }
        }

        private sealed class ProfileGeneric<T>
        {
            internal void Tick()
            {
            }

            internal sealed class ProfileInner<U>
            {
                internal void Tick()
                {
                }
            }
        }

        private sealed class ProfileInnerOfInt
        {
            internal void Tick()
            {
            }
        }

        private static class FirstOwner
        {
            internal sealed class ProfileTwin
            {
                internal void Tick()
                {
                }
            }
        }

        private static class SecondOwner
        {
            internal sealed class ProfileTwin
            {
                internal void Tick()
                {
                }
            }
        }
    }
}
