namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The selected GameObjects an answer can hold, and how many selected ones it leaves out because they are inactive.
    /// </summary>
    public sealed class SelectedGameObjects
    {
        public SelectedGameObjects(GameObjectDetails[] found, int inactiveCount)
        {
            Found = found ?? throw new System.ArgumentNullException(nameof(found));
            InactiveCount = inactiveCount;
        }

        public GameObjectDetails[] Found { get; }

        public int InactiveCount { get; }
    }
}
