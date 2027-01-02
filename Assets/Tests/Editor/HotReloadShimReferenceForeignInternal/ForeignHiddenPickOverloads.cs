using System;
using System.Collections;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.ShimReferenceForeignInternal
{
    /// <summary>
    /// Public class of an assembly other than the one hot reload patches, whose public overload takes
    /// any value while a private one takes an ArraySegment. The patch's compile keeps this
    /// assembly's private members hidden, because it grants no internals, so a referencing
    /// assembly's call binds to the public overload in the patch as in Unity's compile.
    /// </summary>
    public static class ForeignHiddenPickOverloads
    {
        public static int Pick(object value)
        {
            return 1;
        }

        private static int Pick(ArraySegment<int> segment)
        {
            return segment.Count;
        }
    }

    /// <summary>
    /// Public class of another assembly that is empty for a loop and keeps another walk to itself.
    /// </summary>
    public class ForeignHiddenPickSequence : IEnumerable
    {
        IEnumerator IEnumerable.GetEnumerator()
        {
            yield break;
        }

        private IEnumerator GetEnumerator()
        {
            yield return 1;
        }
    }

    /// <summary>
    /// Public class of another assembly whose hidden overload fits an int better and gives another type.
    /// </summary>
    public class ForeignHiddenPickParts
    {
        public static string[] Get(long count)
        {
            return new[] { "parts" };
        }

        protected static KeyValuePair<int, int>[] Get(int count)
        {
            return new[] { new KeyValuePair<int, int>(count, count) };
        }
    }

    /// <summary>
    /// Private extension method of this assembly that fits a string argument better than the edited
    /// assembly's overloads in the same namespace. The patch's compile keeps it hidden.
    /// </summary>
    public static class ForeignHiddenElectExtensions
    {
        private static int Elect(this int value, string other)
        {
            return 3;
        }
    }
}

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Has the name of a class that a test adds to another assembly, and is no form of it.
    /// </summary>
    internal static class HotReloadCompilerCalledNamesake
    {
    }
}
