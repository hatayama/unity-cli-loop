namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What an item the Profiler recorded means for the numbers of a frame.
    /// </summary>
    internal enum ProfileMarkerKind
    {
        /// <summary>Work of the engine with a name that says something, for example Instantiate.</summary>
        Engine,

        /// <summary>A managed method.</summary>
        Method,

        /// <summary>The item that holds the whole game frame.</summary>
        PlayerLoop,

        /// <summary>A stage of the frame or a wrapper around scripts; its name says nothing about the project.</summary>
        Wrapper,

        /// <summary>Waiting for the frame rate limit or the display.</summary>
        Wait,

        /// <summary>Work that is only there because the game is measured and driven: the Profiler's and uloop's.</summary>
        ToolOverhead,

        /// <summary>A managed allocation.</summary>
        Allocation
    }
}
