using System.Collections;
using System.Collections.Generic;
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
    /// Lets any code take it apart.
    /// </summary>
    public class HotReloadCompilerCalledParts
    {
        public void Deconstruct(out int first, out int second)
        {
            first = 1;
            second = 2;
        }
    }

    /// <summary>
    /// Has members for the classes that derive from it.
    /// </summary>
    public class HotReloadCompilerCalledKeeper : HotReloadCompilerCalledParts
    {
        public static int Kind()
        {
            return 1;
        }

        public static void Log()
        {
        }

        protected new void Deconstruct(out int first, out int second)
        {
            first = 3;
            second = 4;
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

        [Conditional("ULOOP_COMPILER_CALLED_TEST")]
        internal new static void Log()
        {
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
        public int Value { get; protected set; }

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
    /// Inherits the match for every element, and keeps a better one for some to itself.
    /// </summary>
    public class HotReloadCompilerCalledBox : HotReloadCompilerCalledBag
    {
        public void AddItself(HotReloadCompilerCalledHeir heir)
        {
            Add(heir);
        }

        private void Add(HotReloadCompilerCalledHeir element)
        {
            Value = 5;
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
    /// A sequence of the edited class whose types do not name it.
    /// </summary>
    public class HotReloadCompilerCalledWalk
    {
        private bool _isAtTheEnd;

        public HotReloadCompilerCalledHost Current { get; } = new HotReloadCompilerCalledHost();

        public HotReloadCompilerCalledWalk GetEnumerator()
        {
            return this;
        }

        public bool MoveNext()
        {
            bool moves = !_isAtTheEnd;
            _isAtTheEnd = true;
            return moves;
        }
    }

    /// <summary>
    /// Hands out the classes, in a file that no reload of the tests is given.
    /// </summary>
    public class HotReloadCompilerCalledOwner
    {
        public HotReloadCompilerCalledHost Host { get; } = new HotReloadCompilerCalledHost();

        public HotReloadCompilerCalledHost[] Several { get; } = { new HotReloadCompilerCalledHost() };

        public List<HotReloadCompilerCalledHost> Listed { get; } = new List<HotReloadCompilerCalledHost> { new HotReloadCompilerCalledHost() };

        public HotReloadCompilerCalledWalk Walk { get; } = new HotReloadCompilerCalledWalk();

        public HotReloadCompilerCalledRecordHeir Record { get; } = new HotReloadCompilerCalledRecordHeir();

        public HotReloadCompilerCalledList List { get; } = new HotReloadCompilerCalledList();

        public HotReloadCompilerCalledInternally Internally { get; } = new HotReloadCompilerCalledInternally();

        public HotReloadCompilerCalledPrivately Privately { get; } = new HotReloadCompilerCalledPrivately();
    }
}
