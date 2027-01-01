namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// The part that the tests do not pass: partial methods that no part implements, and one that
    /// this part does.
    /// </summary>
    public partial class HotReloadUnimplementedPartialHost
    {
        partial void Plain();

        static partial void Shared(int number);

        partial void WithRef(ref int number);

        partial void Generated(ref int number);

        partial void Implemented(ref int number);

        partial void Implemented(ref int number)
        {
            number += 40;
        }
    }
}
