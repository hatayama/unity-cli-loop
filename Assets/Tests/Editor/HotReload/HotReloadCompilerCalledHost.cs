using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Methods that the compiler calls for other syntax, with an answer of their own. A method that an
    /// edit adds to the class below hides them.
    /// </summary>
    public class HotReloadCompilerCalledBase : IEnumerable<int>
    {
        public int Sum { get; protected set; }

        public void Deconstruct(out int first, out int second)
        {
            first = 1;
            second = 2;
        }

        public IEnumerator<int> GetEnumerator()
        {
            yield return 3;
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public int Select(Func<int, int> selector)
        {
            return selector(4);
        }

        public void Add(int number)
        {
            Sum += number;
        }

        public void Add(object other)
        {
            Sum = 4;
        }

        public void Give(out object value)
        {
            value = 1;
        }

        public int Mark = 8;

        public static int Current => 1;

        public static void Log(object value)
        {
        }

        public int Take(Func<object> make)
        {
            return 1;
        }

        public HotReloadCompilerCalledBase Where(Func<int, bool> test, int skipped = 0)
        {
            return this;
        }

        public static int Kind()
        {
            return 1;
        }

        public class Part
        {
            public static int Number => 8;
        }

        public int Length => 6;

        public Func<int> Read => () => 1;

        public Func<int> this[string name] => () => name.Length;

        public int Pick(object other)
        {
            return 1;
        }

        public int this[int index] => index;

        public TaskAwaiter<int> GetAwaiter()
        {
            return Task.FromResult(5).GetAwaiter();
        }
    }

    /// <summary>
    /// The class that the tests edit.
    /// </summary>
    public class HotReloadCompilerCalledHost : HotReloadCompilerCalledBase
    {
        public int Run()
        {
            return -1;
        }

        public Task<int> RunAsync()
        {
            return Task.FromResult(-1);
        }

        public int Value
        {
            get { return -1; }
        }

        [System.Diagnostics.Conditional("ULOOP_COMPILER_CALLED_TEST")]
        public static void Trace(object value)
        {
        }

        [System.Diagnostics.Conditional("ULOOP_COMPILER_CALLED_TEST")]
        public void Note(HotReloadCompilerCalledInternally other)
        {
        }

        public int Weigh(HotReloadCompilerCalledInternally other)
        {
            return 1;
        }

        public int Say(string text)
        {
            return 1;
        }

        public int Repeat(HotReloadCompilerCalledInternally other, int times = 1)
        {
            return 1;
        }

        public int Hold(object value)
        {
            return 1;
        }

        public int Hold(in long value)
        {
            return 1;
        }

        public int Any<T>(T value)
        {
            return 1;
        }
    }

    /// <summary>
    /// Stands for a number, and a number for it.
    /// </summary>
    public struct HotReloadCompilerCalledCoin
    {
        public static implicit operator int(HotReloadCompilerCalledCoin coin)
        {
            return 1;
        }

        public static implicit operator HotReloadCompilerCalledCoin(int number)
        {
            return default;
        }
    }

    /// <summary>
    /// Inherits from a class of a file that no reload of the tests is given.
    /// </summary>
    public class HotReloadCompilerCalledHeir : HotReloadCompilerCalledVeil
    {
        public int Inherit()
        {
            return -2;
        }
    }

    /// <summary>
    /// Inherits from the collection of that file.
    /// </summary>
    public class HotReloadCompilerCalledBagHeir : HotReloadCompilerCalledBag
    {
        public int Fill()
        {
            return -3;
        }
    }

    /// <summary>
    /// A record that reads its own member.
    /// </summary>
    public record HotReloadCompilerCalledRecord
    {
        public int Mark = 1;

        public int ReadMark()
        {
            return Mark;
        }
    }

    /// <summary>
    /// Inherits that member.
    /// </summary>
    public record HotReloadCompilerCalledRecordHeir : HotReloadCompilerCalledRecord
    {
        public const int Nothing = 0;
    }

    /// <summary>
    /// Gives its elements through the interface alone.
    /// </summary>
    public class HotReloadCompilerCalledList : IEnumerable<int>
    {
        IEnumerator<int> IEnumerable<int>.GetEnumerator()
        {
            yield return 3;
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            yield return 3;
        }
    }

    /// <summary>
    /// Gives its elements through the interface, and has another way for its own assembly.
    /// </summary>
    public class HotReloadCompilerCalledRoute : IEnumerable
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
    /// Takes the extension method that a test adds.
    /// </summary>
    public static class HotReloadCompilerCalledHostExtensions
    {
        public const int Unrelated = 0;

        public static int Read(this int number)
        {
            return 1;
        }
    }
}
