using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A class whose members an edit makes public. Every member answers with a value of its own.
    /// </summary>
    public class HotReloadWidenedMemberHost : HotReloadWidenedMemberQueried
    {
        internal int Field = 1;

        internal static int StaticField = 2;

        internal const int Constant = 3;

        internal int Digits { get; set; } = 4;

        public int OnlySetHidden { get; internal set; } = 5;

        public static int ReadHidden { internal get; set; } = 17;

        public List<int> Filled { internal get; set; } = new List<int>();

        internal static HotReloadWidenedMemberCall Call = () => 24;

        internal static HotReloadWidenedMemberChoice Choice = HotReloadWidenedMemberChoice.Some;

        internal static List<HotReloadWidenedMemberItem> Items = new List<HotReloadWidenedMemberItem> { new HotReloadWidenedMemberItem() };

        internal static HotReloadWidenedMemberAmount Amount = new HotReloadWidenedMemberAmount();

        internal static HotReloadWidenedMemberSource Source = new HotReloadWidenedMemberSource();

        internal static HotReloadWidenedMemberCastable Castable = new HotReloadWidenedMemberCastable();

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

        public int this[string text] => text.Length;

        internal int this[int index] => index + 7;

        internal int Method(int added)
        {
            return added + 8;
        }

        internal int Method(string text)
        {
            return text.Length;
        }

        private static int Same()
        {
            return 18;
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
    /// What a query of the host itself reads from, unless an edit adds another method for it.
    /// </summary>
    public class HotReloadWidenedMemberQueried
    {
        public int Select(Func<int, int> selector)
        {
            return selector(55);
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
    /// A list whose element can be counted from the end once an edit makes its length public.
    /// </summary>
    public sealed class HotReloadWidenedMemberHiddenLength
    {
        internal int Length => 1;

        public int this[int index] => index + 19;
    }

    /// <summary>
    /// A delegate and an enum that an edit makes public.
    /// </summary>
    internal delegate int HotReloadWidenedMemberCall();

    internal enum HotReloadWidenedMemberChoice
    {
        None,
        Some = 25
    }

    /// <summary>
    /// A class that an edit makes public, for lists of it.
    /// </summary>
    internal sealed class HotReloadWidenedMemberItem
    {
        public int Number = 20;
    }

    /// <summary>
    /// A class that an edit makes public, whose operators the compiler calls.
    /// </summary>
    internal sealed class HotReloadWidenedMemberAmount
    {
        public static int operator -(HotReloadWidenedMemberAmount amount)
        {
            return 41;
        }

        public static int operator *(HotReloadWidenedMemberAmount amount, int factor)
        {
            return 42 * factor;
        }

        public static int operator +(int sum, HotReloadWidenedMemberAmount amount)
        {
            return sum + 43;
        }

        public static HotReloadWidenedMemberAmount operator ++(HotReloadWidenedMemberAmount amount)
        {
            return null;
        }

        public static implicit operator long(HotReloadWidenedMemberAmount amount)
        {
            return 44;
        }

        public static explicit operator string(HotReloadWidenedMemberAmount amount)
        {
            return "45";
        }

        public static bool operator true(HotReloadWidenedMemberAmount amount)
        {
            return true;
        }

        public static bool operator false(HotReloadWidenedMemberAmount amount)
        {
            return false;
        }
    }

    /// <summary>
    /// A class that an edit makes public, whose operator no comparison calls.
    /// </summary>
    internal sealed class HotReloadWidenedMemberToken
    {
        public static int operator -(HotReloadWidenedMemberToken token)
        {
            return 56;
        }
    }

    /// <summary>
    /// A class that is not public, and compares itself.
    /// </summary>
    internal class HotReloadWidenedMemberEqual
    {
        public static bool operator ==(HotReloadWidenedMemberEqual left, HotReloadWidenedMemberEqual right)
        {
            return true;
        }

        public static bool operator !=(HotReloadWidenedMemberEqual left, HotReloadWidenedMemberEqual right)
        {
            return false;
        }

        public static bool operator ==(HotReloadWidenedMemberEqual left, int right)
        {
            return true;
        }

        public static bool operator !=(HotReloadWidenedMemberEqual left, int right)
        {
            return false;
        }

        public static bool operator ==(int left, HotReloadWidenedMemberEqual right)
        {
            return true;
        }

        public static bool operator !=(int left, HotReloadWidenedMemberEqual right)
        {
            return false;
        }

        public override bool Equals(object other)
        {
            return true;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }

    /// <summary>
    /// A class that compares itself by what it inherits.
    /// </summary>
    internal class HotReloadWidenedMemberDerivedEqual : HotReloadWidenedMemberEqual
    {
    }

    /// <summary>
    /// A public class that compares itself with a value of any type.
    /// </summary>
    public sealed class HotReloadWidenedMemberMatch<T>
    {
        public static bool operator ==(HotReloadWidenedMemberMatch<T> left, T right)
        {
            return true;
        }

        public static bool operator !=(HotReloadWidenedMemberMatch<T> left, T right)
        {
            return false;
        }

        public override bool Equals(object other)
        {
            return true;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }

    /// <summary>
    /// Extension methods that take a value apart, one of them hidden.
    /// </summary>
    public static class HotReloadWidenedMemberBoxExtensions
    {
        public static void Deconstruct<T>(this HotReloadWidenedMemberBox<T> box, out (T, int) pair, out int rest)
        {
            pair = (default, 1);
            rest = 2;
        }

        internal static void Deconstruct(this string text, out int first, out int second)
        {
            first = text.Length;
            second = 1;
        }
    }

    /// <summary>
    /// What a query reads from, with a method that an edit makes public.
    /// </summary>
    public sealed class HotReloadWidenedMemberSource
    {
        internal int Select(Func<int, int> selector)
        {
            return selector(1);
        }

        internal int SelectMany(Func<int, int[]> source, Func<int, int, int> project)
        {
            return project(1, source(1)[0]);
        }
    }

    /// <summary>
    /// What a query reads from as numbers, with a conversion that an edit makes public.
    /// </summary>
    public sealed class HotReloadWidenedMemberCastable
    {
        internal IEnumerable<T> Cast<T>()
        {
            return new[] { 53 }.Cast<T>();
        }
    }

    /// <summary>
    /// A number that an edit makes public, which counts through its conversions.
    /// </summary>
    internal struct HotReloadWidenedMemberStep
    {
        public static implicit operator int(HotReloadWidenedMemberStep step)
        {
            return 54;
        }

        public static implicit operator HotReloadWidenedMemberStep(int number)
        {
            return default(HotReloadWidenedMemberStep);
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
