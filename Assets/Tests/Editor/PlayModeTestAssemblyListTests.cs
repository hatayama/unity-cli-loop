using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that the Test Framework looks for the assemblies with PlayMode tests again after it was made to forget them.
    /// </summary>
    public sealed class PlayModeTestAssemblyListTests
    {
        /// <summary>
        /// Verifies a second run in one domain finds the PlayMode tests when the list is forgotten before Play Mode starts, and
        /// that it finds none without that.
        /// </summary>
        [Test]
        public void Forget_BeforePlayModeStarts_BringsTheAssembliesBack()
        {
            PlayModeTestAssemblyList.Forget(typeof(ProviderOfTestFramework18));
            Assert.That(ProviderOfTestFramework18.CountAssembliesOfARun(), Is.EqualTo(1), "the first run");
            Assert.That(ProviderOfTestFramework18.CountAssembliesOfARun(), Is.EqualTo(0), "a second run without help");

            PlayModeTestAssemblyList.Forget(typeof(ProviderOfTestFramework18));

            Assert.That(ProviderOfTestFramework18.CountAssembliesOfARun(), Is.EqualTo(1), "a run after the list was forgotten");
        }

        /// <summary>
        /// Verifies a version of the Test Framework without this type or this list is left alone.
        /// </summary>
        [TestCase(null)]
        [TestCase(typeof(PlayModeTestAssemblyListTests))]
        public void Forget_WithoutSuchAList_DoesNothing(Type provider)
        {
            Assert.DoesNotThrow(() => PlayModeTestAssemblyList.Forget(provider));
        }

        /// <summary>
        /// Verifies the installed Test Framework keeps its list under the name that is looked for.
        /// </summary>
        [Test]
        public void TheInstalledTestFramework_KeepsTheListUnderThisName()
        {
            Type provider = typeof(UnityTestAttribute).Assembly.GetType(PlayModeTestAssemblyList.ProviderTypeName);

            FieldInfo list = provider?.GetField(
                PlayModeTestAssemblyList.ListFieldName, BindingFlags.Static | BindingFlags.NonPublic);

            Assert.That(list, Is.Not.Null);
        }

        // Handles its list like Test Framework 1.8: Play Mode empties it, and an empty list counts as a loaded one.
        private static class ProviderOfTestFramework18
        {
            private static List<string> m_LoadedAssemblies;

            internal static int CountAssembliesOfARun()
            {
                m_LoadedAssemblies?.Clear();
                m_LoadedAssemblies ??= new List<string> { "Tests.PlayMode" };
                return m_LoadedAssemblies.Count;
            }
        }
    }
}
