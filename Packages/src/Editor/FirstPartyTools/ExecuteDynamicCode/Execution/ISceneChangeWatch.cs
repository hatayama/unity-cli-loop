using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Follows what one command does to the open scenes, from right before it starts until it is over.
    /// </summary>
    internal interface ISceneChangeWatch : IDisposable
    {
        /// <summary>
        /// Ends the watch and tells the caller of the command what became of its changes in the open scenes.
        /// Returns null when there is nothing to tell.
        /// </summary>
        string End(CommandOutcome outcome);
    }
}
