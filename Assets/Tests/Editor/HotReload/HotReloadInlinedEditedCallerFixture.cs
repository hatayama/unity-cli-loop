using System;
using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Methods the tests edit into callers of <see cref="HotReloadInlinedBodyFixture"/>, so that the
    /// code that holds the copy is code hot reload brought in.
    /// </summary>
    internal static class HotReloadInlinedEditedCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Plain()
        {
            return -1;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Func<int> MakeLambda()
        {
            return () => -2;
        }

        // The lock is gone with the edit, so nothing speaks against another replacement after it.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.Synchronized)]
        internal static int Synchronized()
        {
            return -4;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int ThroughIntroducedType()
        {
            return -3;
        }
    }
}
