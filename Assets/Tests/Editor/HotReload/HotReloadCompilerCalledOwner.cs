using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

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
    /// Lets any code take it apart, fill it and walk through it.
    /// </summary>
    public class HotReloadCompilerCalledParts : IEnumerable
    {
        public int Filled { get; protected set; }

        public void Add(object element)
        {
            Filled = 1;
        }

        public IEnumerator GetEnumerator()
        {
            yield return 1;
        }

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

        protected new void Add(object element)
        {
            Filled = 2;
        }

        // The warning says that the loop passes over the method below, which is what the tests need.
#pragma warning disable CS0279
        public int FirstOfItself()
        {
            foreach (int number in this)
            {
                return number;
            }

            return 0;
        }
#pragma warning restore CS0279

        protected new IEnumerator GetEnumerator()
        {
            yield return 2;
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

        public void Add(int element)
        {
            Value = 4;
        }

        protected void Add(long element)
        {
            Value = 6;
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
    /// A collection with a better match for the edited class that any code may call.
    /// </summary>
    public class HotReloadCompilerCalledShelf : IEnumerable
    {
        public int Value { get; private set; }

        public void Add(object element)
        {
            Value = 1;
        }

        public void Add(HotReloadCompilerCalledHost element)
        {
            Value = 2;
        }

        public IEnumerator GetEnumerator()
        {
            yield break;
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

        internal IEnumerator GetEnumerator<T>()
        {
            yield return default(T);
        }

        protected IEnumerator GetEnumerator(int first = 0)
        {
            yield return first;
        }

        private void Add(HotReloadCompilerCalledHeir element)
        {
            Value = 5;
        }
    }

    /// <summary>
    /// Gives its elements one after the other, in another way to its own assembly.
    /// </summary>
    public class HotReloadCompilerCalledStream : IAsyncEnumerable<int>
    {
        async IAsyncEnumerator<int> IAsyncEnumerable<int>.GetAsyncEnumerator(CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return 1;
        }

        internal async IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield return 2;
        }
    }

    /// <summary>
    /// Has another way for its own assembly, which needs an argument.
    /// </summary>
    public class HotReloadCompilerCalledBypass : IAsyncEnumerable<int>
    {
        async IAsyncEnumerator<int> IAsyncEnumerable<int>.GetAsyncEnumerator(CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return 1;
        }

        internal async IAsyncEnumerator<int> GetAsyncEnumerator(int first)
        {
            await Task.CompletedTask;
            yield return first;
        }
    }

    /// <summary>
    /// Has another way for its own assembly, which needs no argument.
    /// </summary>
    public class HotReloadCompilerCalledShortcut : IAsyncEnumerable<int>
    {
        public async IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield return 1;
        }

        internal async IAsyncEnumerator<int> GetAsyncEnumerator()
        {
            await Task.CompletedTask;
            yield return 2;
        }
    }

    /// <summary>
    /// Has another way for its own assembly, which comes after the one that needs no argument.
    /// </summary>
    public class HotReloadCompilerCalledDetour : IAsyncEnumerable<int>
    {
        internal async IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield return 2;
        }

        public async IAsyncEnumerator<int> GetAsyncEnumerator()
        {
            await Task.CompletedTask;
            yield return 1;
        }

        IAsyncEnumerator<int> IAsyncEnumerable<int>.GetAsyncEnumerator(CancellationToken cancellationToken)
        {
            return GetAsyncEnumerator(cancellationToken);
        }
    }

    /// <summary>
    /// Keeps another way to itself, which belongs to no value of it.
    /// </summary>
    public class HotReloadCompilerCalledShared : IEnumerable
    {
        IEnumerator IEnumerable.GetEnumerator()
        {
            yield return 1;
        }

        private static IEnumerator GetEnumerator()
        {
            yield return 2;
        }
    }

    /// <summary>
    /// Has another way for its own assembly.
    /// </summary>
    public class HotReloadCompilerCalledPath : IEnumerable
    {
        IEnumerator IEnumerable.GetEnumerator()
        {
            yield return 1;
        }

        internal IEnumerator GetEnumerator()
        {
            yield return 2;
        }
    }

    /// <summary>
    /// Has another way for its own assembly, and one that it keeps to itself.
    /// </summary>
    public class HotReloadCompilerCalledTrail : IAsyncEnumerable<int>
    {
        async IAsyncEnumerator<int> IAsyncEnumerable<int>.GetAsyncEnumerator(CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return 1;
        }

        internal async IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield return 2;
        }

        private async IAsyncEnumerator<int> GetAsyncEnumerator()
        {
            await Task.CompletedTask;
            yield return 3;
        }
    }

    /// <summary>
    /// Gives a sequence to everyone, and keeps one without such a way to itself.
    /// </summary>
    public class HotReloadCompilerCalledStore
    {
        public static HotReloadCompilerCalledPath Make(object key)
        {
            return new HotReloadCompilerCalledPath();
        }

        internal static HotReloadCompilerCalledPath Open()
        {
            return new HotReloadCompilerCalledPath();
        }

        private static int[] Make(int key)
        {
            return new[] { key };
        }

        protected class Sequence : IEnumerable
        {
            IEnumerator IEnumerable.GetEnumerator()
            {
                yield return 1;
            }

            internal IEnumerator GetEnumerator()
            {
                yield return 2;
            }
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

        public static HotReloadCompilerCalledKeeper[] Around(HotReloadCompilerCalledKeeper keeper)
        {
            return new[] { keeper };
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

        public (HotReloadCompilerCalledHost Host, int Number) Pair { get; } = (new HotReloadCompilerCalledHost(), 5);

        public HotReloadCompilerCalledRecordHeir Record { get; } = new HotReloadCompilerCalledRecordHeir();

        public HotReloadCompilerCalledList List { get; } = new HotReloadCompilerCalledList();

        public HotReloadCompilerCalledCoin Coin { get; }

        public HotReloadCompilerCalledInternally Internally { get; } = new HotReloadCompilerCalledInternally();

        public HotReloadCompilerCalledPrivately Privately { get; } = new HotReloadCompilerCalledPrivately();
    }
}
