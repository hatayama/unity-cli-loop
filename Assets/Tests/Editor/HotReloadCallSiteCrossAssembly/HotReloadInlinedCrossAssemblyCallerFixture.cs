using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Callers of short bodies of another assembly, so the callers are looked for beyond the
    /// assembly that was edited.
    /// </summary>
    public static class HotReloadInlinedCrossAssemblyCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Read()
        {
            return HotReloadInlinedBodyFixture.Probe;
        }

        /// <summary>
        /// Edited into a caller by a test. A later reload of the other assembly does not apply this
        /// file again, as it does for the edited files of its own.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int EditedBefore()
        {
            return -5;
        }

        /// <summary>Edited into a caller by a test, in the same run as the body it calls.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int EditedTogether()
        {
            return -6;
        }
    }
}
