using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Bodies the JIT copies into their callers in Release mode. The callers live in files of their
    /// own, so that an edit of this file leaves them as they were compiled.
    /// </summary>
    /// <remarks>
    /// Why one body per test: the first patch of a method keeps the JIT from copying it for the rest
    /// of the domain, so a second test on the same body would pass without anything being rebuilt.
    /// </remarks>
    public static class HotReloadInlinedBodyFixture
    {
        public static int Probe => 1;

        public static int ChainProbe => 1;

        public static int StuckCallerProbe => 1;

        public static int FirstOfTwoProbes => 1;

        public static int SecondOfTwoProbes => 10;

        public static int EditedCallerProbe => 1;

        public static int SameRunProbe => 1;

        public static int IntroducedCallerProbe => 1;

        // Longer than any body the JIT copies on its own.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int MarkedProbe(int value)
        {
            int sum = value * 2 + value * 3 + value * 5 + value * 7;
            for (int index = 0; index < 3; index++)
            {
                sum += index * value;
            }

            return sum + 1;
        }
    }
}
