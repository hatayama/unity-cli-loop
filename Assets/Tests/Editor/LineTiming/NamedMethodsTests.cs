using System;
using System.Linq;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Tests.Editor.LineTimingFixtures;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Checks which method a name stands for.
    /// </summary>
    public sealed class NamedMethodsTests
    {
        private const string FixtureNamespace = "io.github.hatayama.UnityCliLoop.Tests.Editor.LineTimingFixtures";

        private static readonly Type[] ScriptTypes =
        {
            typeof(LineTimingFixture),
            typeof(LineTimingFixture.Counter),
            typeof(LineTimingFixtureBase),
            typeof(DerivedLineTimingFixture),
            typeof(Counter),
        };

        /// <summary>
        /// Verifies the short name, the full name, both signs for nested types and parentheses all find the method.
        /// </summary>
        [TestCase("LineTimingFixture.CallHelper")]
        [TestCase("LineTimingFixture.CallHelper()")]
        [TestCase(" LineTimingFixtures.LineTimingFixture.CallHelper ")]
        [TestCase(FixtureNamespace + ".LineTimingFixture.CallHelper")]
        public void Find_ForEachWayToWriteAType_FindsTheMethod(string name)
        {
            NamedMethods found = NamedMethods.Find(name, ScriptTypes);

            Assert.That(found.Refusal, Is.Null);
            Assert.That(found.DisplayName, Is.EqualTo(FixtureNamespace + ".LineTimingFixture.CallHelper()"));
            Assert.That(found.Overloads.Single().DeclaringType, Is.EqualTo(typeof(LineTimingFixture)));
        }

        /// <summary>
        /// Verifies a nested type is found by both signs, and by its short name when only it has the method.
        /// </summary>
        [TestCase("LineTimingFixture.Counter.CountTo")]
        [TestCase("LineTimingFixture+Counter.CountTo")]
        [TestCase("Counter.CountTo")]
        public void Find_ForAMethodOfANestedType_FindsIt(string name)
        {
            NamedMethods found = NamedMethods.Find(name, ScriptTypes);

            Assert.That(found.DisplayName, Is.EqualTo(FixtureNamespace + ".LineTimingFixture.Counter.CountTo()"));
        }

        /// <summary>
        /// Verifies a short name that several methods have is refused with their full names.
        /// </summary>
        [Test]
        public void Find_ForANameOfSeveralMethods_ListsThem()
        {
            NamedMethods found = NamedMethods.Find("Counter.CountTo", ScriptTypes.Append(typeof(SecondOuter.Counter)).ToArray());

            Assert.That(found.Overloads, Is.Empty);
            Assert.That(found.Refusal, Does.Contain("LineTimingFixture.Counter.CountTo()").And.Contain("SecondOuter.Counter.CountTo()"));
        }

        /// <summary>
        /// Verifies a method that a type only inherits from another script is found where it is declared.
        /// </summary>
        [Test]
        public void Find_ForAnInheritedMethod_FindsTheBaseType()
        {
            NamedMethods found = NamedMethods.Find("DerivedLineTimingFixture.StepInBaseType", ScriptTypes);

            Assert.That(found.DisplayName, Does.EndWith("LineTimingFixtureBase.StepInBaseType()"));
            Assert.That(found.Overloads.Single().DeclaringType, Is.EqualTo(typeof(LineTimingFixtureBase)));
        }

        /// <summary>
        /// Verifies a method that implements an interface explicitly is found without naming the interface.
        /// </summary>
        [Test]
        public void Find_ForAnExplicitInterfaceMethod_FindsItByItsShortName()
        {
            NamedMethods found = NamedMethods.Find("Disposed.Dispose", new[] { typeof(Disposed) });

            Assert.That(found.Refusal, Is.Null);
            Assert.That(found.DisplayName, Does.EndWith("NamedMethodsTests.Disposed.Dispose()"));
        }

        /// <summary>
        /// Verifies all overloads belong to one name.
        /// </summary>
        [Test]
        public void Find_ForAnOverloadedMethod_ReturnsAllOverloads()
        {
            Assert.That(NamedMethods.Find("LineTimingFixture.Add", ScriptTypes).Overloads.Count, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a name that stands for nothing is refused with what to write instead.
        /// </summary>
        [TestCase("CallHelper", "Write it as Type.Method")]
        [TestCase("LineTimingFixture.", "Write it as Type.Method")]
        [TestCase("Fixture.CallHelper", "No script of this project declares a type named 'Fixture'")]
        [TestCase("LineTimingFixture.Helper", "It has get_Steps, SleepBetweenTwoSteps, AddUp")]
        [TestCase("LineTimingFixture.ToString", "is not in a script of this project")]
        public void Find_ForAnUnknownName_SaysWhatToWrite(string name, string expected)
        {
            NamedMethods found = NamedMethods.Find(name, ScriptTypes);

            Assert.That(found.Overloads, Is.Empty);
            Assert.That(found.Refusal, Does.Contain(expected));
        }

        private sealed class Disposed : IDisposable
        {
            void IDisposable.Dispose()
            {
            }
        }

        // Has the short name of a type the fixture nests, but not its method.
        private sealed class Counter
        {
        }

        private static class SecondOuter
        {
            internal sealed class Counter
            {
                internal void CountTo()
                {
                }
            }
        }
    }
}
