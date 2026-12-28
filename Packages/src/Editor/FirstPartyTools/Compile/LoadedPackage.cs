namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One package Unity has loaded, as far as it matters for telling whether it changed.
    /// </summary>
    internal sealed class LoadedPackage
    {
        public string Version { get; set; }

        /// <summary>
        /// Where the package comes from, so a package that keeps its version but is taken from another
        /// place or git revision still counts as changed.
        /// </summary>
        public string Source { get; set; }
    }
}
