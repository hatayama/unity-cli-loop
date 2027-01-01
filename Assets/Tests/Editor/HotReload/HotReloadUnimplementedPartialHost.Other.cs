namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// The part that the tests do not pass: partial methods that no part implements, and one that
    /// this part does.
    /// </summary>
    public partial class HotReloadUnimplementedPartialHost
    {
        public enum HotReloadUnimplementedPartialKind
        {
            None
        }

        partial void Plain();

        static partial void Shared(int number);

        partial void WithRef(ref int number);

        partial void DeletedHere(ref int number);

        partial void Overloaded(ref int number);

        partial void Merged(ref int number);

        partial void Merged(ref int number)
        {
            number += 82;
        }

        partial void Implemented(ref int number);

        partial void Implemented(ref int number)
        {
            number += 40;
        }

        partial void ImplementedElsewhere(ref int number)
        {
            number += 70;
        }

        public int NumberOfOther()
        {
            int number = 0;
            Implemented(ref number);
            return number;
        }
    }
}
