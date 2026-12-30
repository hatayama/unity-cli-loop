/// <summary>
/// One const or enum member whose value in the edited source is not in the compiled assembly.
/// </summary>
internal sealed class ConstDrift
{
    internal ConstDrift(string warning, string waitingLabel)
    {
        Warning = warning;
        WaitingLabel = waitingLabel;
    }

    /// <summary>What the edit does in this run and how to deal with it.</summary>
    internal string Warning { get; }

    /// <summary>Names the edit when it waits for a compile; null when the run applies it.</summary>
    internal string WaitingLabel { get; }
}
