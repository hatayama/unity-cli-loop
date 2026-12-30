using System;
using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Compiled host whose one method the level-2 caller-note backfill E2E edits; its caller chain
    /// runs through the cross-assembly relay to the level-2 fixture assembly, so a cold run's
    /// backfill must read both dlls before the next run reads none.
    /// </summary>
    public class HotReloadCallerNoteBackfillLevel2E2EFixture
    {
        // Longer than a body the JIT copies into its callers: a run that edits such a body reads the
        // dlls of its callers itself, and would leave the note step none to refuse.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Read()
        {
            int sum = 0;
            for (int index = 0; index < 3; index++)
            {
                sum += index * index;
            }

            if (sum != 5)
            {
                throw new InvalidOperationException("The sum of the squares below three is five.");
            }

            return 1;
        }
    }
}
