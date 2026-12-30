using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A caller of a short body of another assembly, so the callers are looked for beyond the
    /// assembly that was edited.
    /// </summary>
    public static class HotReloadInlinedCrossAssemblyCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Read()
        {
            return HotReloadInlinedBodyFixture.Probe;
        }
    }
}
