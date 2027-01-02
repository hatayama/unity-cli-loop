namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A caller in another file than <see cref="HotReloadConditionalCallHost"/>, and one that begins
    /// without a using directive.
    /// </summary>
    public class HotReloadConditionalCallNeighbor
    {
        public int Run(HotReloadConditionalCallHost host)
        {
            return -1;
        }
    }
}
