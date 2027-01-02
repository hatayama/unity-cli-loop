using System.Collections;
using System.Diagnostics;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Hides what the compiler calls behind methods of the same assembly only.
    /// </summary>
    public class HotReloadCompilerCalledInternally : HotReloadCompilerCalledBase
    {
        internal new int Mark = 80;

        internal new int Length => 60;

        internal new static int Kind()
        {
            return 2;
        }

        internal new void Deconstruct(out int first, out int second)
        {
            first = 10;
            second = 20;
        }

        internal new void Add(int number)
        {
            Sum += number * 10;
        }

        public int Own()
        {
            return 7;
        }
    }

    /// <summary>
    /// Has methods with the names of what the compiler calls, for itself only.
    /// </summary>
    public class HotReloadCompilerCalledPrivately : HotReloadCompilerCalledBase
    {
        public int AddTenTimes(int number)
        {
            Add(number);
            Deconstruct(out int first, out int second);
            return Sum + first + second;
        }

        private new void Deconstruct(out int first, out int second)
        {
            first = 10;
            second = 20;
        }

        private new void Add(int number)
        {
            Sum += number * 10;
        }
    }

    /// <summary>
    /// Has members for the classes that derive from it.
    /// </summary>
    public class HotReloadCompilerCalledKeeper
    {
        public static int Kind()
        {
            return 1;
        }

        protected int Kept()
        {
            return 90;
        }

        protected int Veiled()
        {
            return 1;
        }
    }

    /// <summary>
    /// Hides two of them behind members of the same assembly only.
    /// </summary>
    public class HotReloadCompilerCalledVeil : HotReloadCompilerCalledKeeper
    {
        internal new static int Kind()
        {
            return 2;
        }

        internal new int Veiled()
        {
            return 2;
        }
    }

    /// <summary>
    /// A collection that keeps the better match for some elements to itself.
    /// </summary>
    public class HotReloadCompilerCalledBag : IEnumerable
    {
        public int Value { get; private set; }

        public void Add(object element)
        {
            Value = 1;
        }

        public void AddItself(HotReloadCompilerCalledHost host)
        {
            Add(host);
        }

        public IEnumerator GetEnumerator()
        {
            yield break;
        }

        protected void Add(string element)
        {
            Value = 3;
        }

        private void Add(HotReloadCompilerCalledHost element)
        {
            Value = 2;
        }
    }

    /// <summary>
    /// Static methods, which the initializer of an added field may call.
    /// </summary>
    public static class HotReloadCompilerCalledFactory
    {
        public static HotReloadCompilerCalledHost Make()
        {
            return new HotReloadCompilerCalledHost();
        }

        [Conditional("ULOOP_COMPILER_CALLED_TEST")]
        public static void Check(bool value)
        {
        }
    }

    /// <summary>
    /// Hands out the classes, in a file that no reload of the tests is given.
    /// </summary>
    public class HotReloadCompilerCalledOwner
    {
        public HotReloadCompilerCalledHost Host { get; } = new HotReloadCompilerCalledHost();

        public HotReloadCompilerCalledInternally Internally { get; } = new HotReloadCompilerCalledInternally();

        public HotReloadCompilerCalledPrivately Privately { get; } = new HotReloadCompilerCalledPrivately();
    }
}
