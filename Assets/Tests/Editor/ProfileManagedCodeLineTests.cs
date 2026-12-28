using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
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
        /// Verifies the address a call returns to leads to the file and the line of that call.
        /// </summary>
        [Test]
        public void Find_ReturnsTheLineOfTheCall()
        {
            (ulong returnAddress, int line) call = Call();

            (string file, int line)? place = ManagedCodeLine.Find(call.returnAddress);

            Assert.That(place?.line, Is.EqualTo(call.line));
            Assert.That(place?.file, Does.EndWith("ProfileManagedCodeLineTests.cs"));
            Assert.That(ManagedCodeLine.Find(16), Is.Null);
        }

        /// <summary>
        /// Verifies an address inside a compiled method leads to its start and its file, and one outside of all code to nothing.
        /// </summary>
        [Test]
        public void FindCodeStart_LeadsFromAnAddressToTheMethod()
        {
            MethodInfo method = GetType().GetMethod(nameof(FindCodeStart_LeadsFromAnAddressToTheMethod));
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

        // Returns where in the calling method it was called, once as an address and once as the compiler counts lines.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (ulong returnAddress, int line) Call([CallerLineNumber] int line = 0)
        {
            StackFrame caller = new StackTrace().GetFrame(1);
            long start = caller.GetMethod().MethodHandle.GetFunctionPointer().ToInt64();
            return ((ulong)(start + caller.GetNativeOffset()), line);
        }

        private static void NeverCalled()
        {
            throw new InvalidOperationException("This method is only looked up.");
        }
    }
}
