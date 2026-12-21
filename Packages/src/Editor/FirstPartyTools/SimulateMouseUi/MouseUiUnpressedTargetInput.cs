#nullable enable

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What an element under the pointer takes when it takes no click or press, so a response can point to the
    /// action that does reach it.
    /// </summary>
    internal enum MouseUiUnpressedTargetInput
    {
        Nothing,
        Drag,
        Drop
    }
}
