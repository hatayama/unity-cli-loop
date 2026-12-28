using System;
using System.Reflection;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the runtime tells where compiled code of this assembly begins and which file it comes from.
    /// </summary>
    public class ProfileManagedCodeLineTests
    {
        /// <summary>
        /// Verifies an address inside a compiled method leads to its start and its file, and one outside of all code to nothing.
        /// </summary>
        [Test]
        public void Find_LeadsFromAnAddressToTheMethod()
        {
            MethodInfo method = GetType().GetMethod(nameof(Find_LeadsFromAnAddressToTheMethod));
            long start = method.MethodHandle.GetFunctionPointer().ToInt64();

            Assert.That(ManagedCodeLine.FindCodeStart((ulong)start + 40), Is.EqualTo(start));
            Assert.That(ManagedCodeLine.FindCodeStart(16), Is.Zero);
            Assert.That(
                ManagedCodeLine.FindSourceFile(method).Replace('\\', '/'),
                Does.EndWith("Assets/Tests/Editor/ProfileManagedCodeLineTests.cs"));
        }

        /// <summary>
        /// Verifies a method that has not run yet has a file too.
        /// </summary>
        [Test]
        public void FindSourceFile_WorksBeforeTheMethodHasRun()
        {
            MethodInfo method = GetType().GetMethod(nameof(NeverCalled), BindingFlags.Static | BindingFlags.NonPublic);

            Assert.That(ManagedCodeLine.FindSourceFile(method), Does.EndWith("ProfileManagedCodeLineTests.cs"));
        }

        private static void NeverCalled()
        {
            throw new InvalidOperationException("This method is only looked up.");
        }
    }
}
