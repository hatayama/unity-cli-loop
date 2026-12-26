namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Decides on which Editor update the compile error count is read again from the Console.
    /// </summary>
    internal static class CompileErrorRecountPolicy
    {
        // Why not every update: reading the Console walks every entry, and the count can only change when a
        // compile ends or Unity's failure flag changes.
        internal static bool ShouldRecount(bool wasCompiling, bool isCompiling, bool wasFailed, bool isFailed)
        {
            return (wasCompiling && !isCompiling) || wasFailed != isFailed;
        }
    }
}
