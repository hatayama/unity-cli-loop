using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A class whose members an edit makes public. Every member answers with a value of its own.
    /// </summary>
    public class HotReloadWidenedMemberHost
    {
        internal int Field = 1;

        internal static int StaticField = 2;

        internal const int Constant = 3;

        internal int Digits { get; set; } = 4;

        public int OnlySetHidden { get; internal set; } = 5;

        internal event Action<int> Changed;

        private event Action Unwatched;

        private int _unchanged = 6;

        public HotReloadWidenedMemberHost()
        {
        }

        internal HotReloadWidenedMemberHost(int field)
        {
            Field = field;
        }

        public int FieldValue => Field;

        public bool IsWatched => Unwatched != null;

        public int HandlerCount => Changed?.GetInvocationList().Length ?? 0;

        internal int this[int index] => index + 7;

        internal int Method(int added)
        {
            return added + 8;
        }

        internal int Method(string text)
        {
            return text.Length;
        }

        protected int ProtectedMethod()
        {
            return 9;
        }

        internal void Deconstruct(out int first, out int second)
        {
            first = 10;
            second = _unchanged;
        }

        internal IEnumerator<int> GetEnumerator()
        {
            yield return 11;
        }

        public int Run()
        {
            return -1;
        }

        public int RunValue
        {
            get { return -2; }
        }

        public Task<int> RunAsync()
        {
            return Task.FromResult(-3);
        }
    }

    /// <summary>
    /// A generic class with members that an edit makes public.
    /// </summary>
    public sealed class HotReloadWidenedMemberBox<T>
    {
        internal event Action<T> Filled;

        public int HandlerCount => Filled?.GetInvocationList().Length ?? 0;

        internal T Return(T value)
        {
            return value;
        }
    }

    /// <summary>
    /// A list whose element can be counted from the end, with a setter that an edit makes public.
    /// </summary>
    public sealed class HotReloadWidenedMemberTail
    {
        public int Last { get; private set; }

        public int Length => 1;

        public int this[int index]
        {
            get { return Last; }
            internal set { Last = value; }
        }
    }

    /// <summary>
    /// A class that an edit makes public, with members that are public already.
    /// </summary>
    internal static class HotReloadWidenedMemberHiddenClass
    {
        public static int Method()
        {
            return 12;
        }

        public static int ExtensionMethod(this HotReloadWidenedMemberHost host)
        {
            return 13;
        }

        public static int ExtensionOfNumber(this int number)
        {
            return number + 14;
        }
    }
}
