using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Compiled type that offers each kind of member once within reach of other assemblies and once
    /// for every way of being out of reach. <see cref="HotReloadMemberUseTableTests"/> replaces the
    /// bodies of <see cref="InClosure"/> and <see cref="InAsync"/> with uses of these members.
    /// </summary>
    /// <remarks>
    /// Every member has a value of its own, and instance members also differ with the seed, so that a
    /// use of the wrong member or of the wrong instance shows. The value of an event is how many
    /// handlers it has; a property that returns a delegate has the value of the field it reads.
    /// </remarks>
    public sealed class HotReloadMemberUseHost
    {
        public const int OpenConst = 7;

        private const int HiddenConst = 8;

        public static int OpenStatic = 9;

        private static int HiddenStatic = 10;

        public static int OpenStaticDigits { get; set; } = 81;

        private static int HiddenStaticDigits { get; set; } = 82;

        // One slot for each indexer, property and method that reads and writes an int in here.
        private readonly int[] _slots = new int[8];

        private readonly HotReloadMemberUsePart[] _indexedParts = new HotReloadMemberUsePart[4];

        /// <summary>What the values of this instance start from.</summary>
        public int Seed { get; }

        public int OpenField;

        private int HiddenField;

        public Func<int, int> OpenCall;

        private Func<int, int> HiddenCall;

        public event Action<int> OpenEvent;

        private event Action<int> HiddenEvent;

        public static event Action<int> OpenStaticEvent;

        private static event Action<int> HiddenStaticEvent;

        // Events that keep their handlers in a field that is no event.
        public event Action<int> OpenKeptEvent
        {
            add { _openKept += value; }
            remove { _openKept -= value; }
        }

        private event Action<int> HiddenKeptEvent
        {
            add { _hiddenKept += value; }
            remove { _hiddenKept -= value; }
        }

        // Members that never touch their instance, so that only the call can notice a missing one.
        public event Action<int> OpenDetachedEvent
        {
            add { }
            remove { }
        }

        private event Action<int> HiddenDetachedEvent
        {
            add { }
            remove { }
        }

        // Members at the edge of what a delegate can carry.
        public ReadOnlySpan<char> OpenText
        {
            get { return "abcd"; }
        }

        public int OpenFifteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15)
        {
            return a1 + a15;
        }

        public int OpenSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            return a1 + a16;
        }

        public static int OpenStaticSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            return a1 + a16;
        }

        public void OpenVoidSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            OpenField = a1 + a16;
        }

        private ReadOnlySpan<char> HiddenText
        {
            get { return "abcd"; }
        }

        private int HiddenFifteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15)
        {
            return a1 + a15;
        }

        private int HiddenSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            return a1 + a16;
        }

        private static int HiddenStaticSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            return a1 + a16;
        }

        private void HiddenVoidSixteen(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16)
        {
            OpenField = a1 + a16;
        }

        public int OpenDetached
        {
            get { return 5; }
            set { }
        }

        private int HiddenDetached
        {
            get { return 5; }
            set { }
        }

        private Action<int> _openKept;

        private Action<int> _hiddenKept;

        public HotReloadMemberUseHost()
            : this(0, 0)
        {
        }

        public HotReloadMemberUseHost(int open)
            : this(0, 1)
        {
        }

        private HotReloadMemberUseHost(char hidden)
            : this(0, 2)
        {
        }

        private HotReloadMemberUseHost(int seed, int madeWith)
        {
            Seed = seed;
            MadeWith = madeWith;
            OpenField = seed + 11;
            HiddenField = seed + 12;
            Open = seed + 13;
            HiddenGet = seed + 14;
            HiddenSet = seed + 15;
            Hidden = seed + 16;
            OpenPart = new HotReloadMemberUsePart(seed + 17);
            HiddenGetPart = new HotReloadMemberUsePart(seed + 18);
            HiddenSetPart = new HotReloadMemberUsePart(seed + 19);
            HiddenPart = new HotReloadMemberUsePart(seed + 20);
            for (int index = 0; index < _slots.Length; index++)
            {
                _slots[index] = seed + 21 + index;
            }

            for (int index = 0; index < _indexedParts.Length; index++)
            {
                _indexedParts[index] = new HotReloadMemberUsePart(seed + 31 + index);
            }

            OpenCall = added => seed + 41 + added;
            HiddenCall = added => seed + 42 + added;
            for (int index = 0; index < 1 + seed / 1000; index++)
            {
                OpenEvent += Ignore;
            }

            for (int index = 0; index < 5 + seed / 1000; index++)
            {
                HiddenEvent += Ignore;
            }

            for (int index = 0; index < 9 + seed / 1000; index++)
            {
                OpenKeptEvent += Ignore;
            }

            for (int index = 0; index < 13 + seed / 1000; index++)
            {
                HiddenKeptEvent += Ignore;
            }
        }

        /// <summary>Which constructor was called: 0 the one without parameters, 1 open, 2 hidden.</summary>
        public int MadeWith { get; }

        /// <summary>An instance that the edited body made, for the test to look at.</summary>
        public HotReloadMemberUseHost Made { get; set; }

        public HotReloadMemberUseHost Self => this;

        public int Open { get; set; }

        public int HiddenGet { private get; set; }

        public int HiddenSet { get; private set; }

        private int Hidden { get; set; }

        public HotReloadMemberUsePart OpenPart { get; set; }

        public HotReloadMemberUsePart HiddenGetPart { private get; set; }

        public HotReloadMemberUsePart HiddenSetPart { get; private set; }

        private HotReloadMemberUsePart HiddenPart { get; set; }

        public Func<int, int> OpenGetCall => OpenCall;

        public Func<int, int> HiddenGetCall
        {
            private get { return HiddenCall; }
            set { HiddenCall = value; }
        }

        public ref int OpenRef => ref _slots[4];

        private ref int HiddenRef => ref _slots[5];

        // Why a key type for each: the overloads tell the four ways of being reachable apart.
        public int this[int open]
        {
            get { return _slots[0]; }
            set { _slots[0] = value; }
        }

        public int this[long hiddenGet]
        {
            private get { return _slots[1]; }
            set { _slots[1] = value; }
        }

        public int this[string hiddenSet]
        {
            get { return _slots[2]; }
            private set { _slots[2] = value; }
        }

        private int this[char hidden]
        {
            get { return _slots[3]; }
            set { _slots[3] = value; }
        }

        public HotReloadMemberUsePart this[uint open]
        {
            get { return _indexedParts[0]; }
            set { _indexedParts[0] = value; }
        }

        public HotReloadMemberUsePart this[ulong hiddenGet]
        {
            private get { return _indexedParts[1]; }
            set { _indexedParts[1] = value; }
        }

        public HotReloadMemberUsePart this[float hiddenSet]
        {
            get { return _indexedParts[2]; }
            private set { _indexedParts[2] = value; }
        }

        private HotReloadMemberUsePart this[double hidden]
        {
            get { return _indexedParts[3]; }
            set { _indexedParts[3] = value; }
        }

        public int OpenMethod(int added)
        {
            return Seed + 51 + added;
        }

        private int HiddenMethod(int added)
        {
            return Seed + 52 + added;
        }

        public int OpenDetachedMethod()
        {
            return 5;
        }

        private int HiddenDetachedMethod()
        {
            return 5;
        }

        public static int OpenStaticMethod(int added)
        {
            return 53 + added;
        }

        private static int HiddenStaticMethod(int added)
        {
            return 54 + added;
        }

        public int OpenOptional(int added = 1)
        {
            return Seed + 55 + added;
        }

        private int HiddenOptional(int added = 1)
        {
            return Seed + 56 + added;
        }

        public int OpenParams(params int[] added)
        {
            return Seed + 57 + added.Length;
        }

        private int HiddenParams(params int[] added)
        {
            return Seed + 58 + added.Length;
        }

        public int OpenByRef(ref int added)
        {
            added++;
            return Seed + 59 + added;
        }

        private int HiddenByRef(ref int added)
        {
            added++;
            return Seed + 60 + added;
        }

        public int OpenGeneric<T>(T added)
        {
            return Seed + 61 + added.GetHashCode();
        }

        private int HiddenGeneric<T>(T added)
        {
            return Seed + 62 + added.GetHashCode();
        }

        public int OpenSpan(ReadOnlySpan<int> added)
        {
            return Seed + 63 + added.Length;
        }

        private int HiddenSpan(ReadOnlySpan<int> added)
        {
            return Seed + 64 + added.Length;
        }

        public ref int OpenRefMethod()
        {
            return ref _slots[6];
        }

        private ref int HiddenRefMethod()
        {
            return ref _slots[7];
        }

        // The symbol is never defined, so the compiler drops the calls with their arguments.
        [Conditional("ULOOP_MEMBER_USE_NEVER_DEFINED")]
        public void OpenConditional(int added)
        {
            OpenField += added;
        }

        [Conditional("ULOOP_MEMBER_USE_NEVER_DEFINED")]
        private void HiddenConditional(int added)
        {
            HiddenField += added;
        }

        public static void Ignore(int value)
        {
        }

        /// <summary>Removes the handlers that a failed test left on the static events.</summary>
        public static void ClearStaticEvents()
        {
            OpenStaticEvent = null;
            HiddenStaticEvent = null;
        }

        public static HotReloadMemberUseHost WithSeed(int seed)
        {
            return new HotReloadMemberUseHost(seed, 0);
        }

        /// <summary>
        /// What each member holds, or returns for the argument 1, or for an event how many handlers
        /// it has, by the text that stands for the member in the table.
        /// </summary>
        public Dictionary<string, int> Values()
        {
            int openArgument = 1;
            int hiddenArgument = 1;
            return new Dictionary<string, int>
            {
                ["OpenConst"] = OpenConst,
                ["HiddenConst"] = HiddenConst,
                ["OpenStatic"] = OpenStatic,
                ["HiddenStatic"] = HiddenStatic,
                ["OpenStaticDigits"] = OpenStaticDigits,
                ["HiddenStaticDigits"] = HiddenStaticDigits,
                ["OpenField"] = OpenField,
                ["HiddenField"] = HiddenField,
                ["Open"] = Open,
                ["HiddenGet"] = HiddenGet,
                ["HiddenSet"] = HiddenSet,
                ["Hidden"] = Hidden,
                ["OpenPart"] = NumberOf(OpenPart),
                ["HiddenGetPart"] = NumberOf(HiddenGetPart),
                ["HiddenSetPart"] = NumberOf(HiddenSetPart),
                ["HiddenPart"] = NumberOf(HiddenPart),
                ["0"] = _slots[0],
                ["0L"] = _slots[1],
                ["\"0\""] = _slots[2],
                ["'0'"] = _slots[3],
                ["OpenRef"] = _slots[4],
                ["HiddenRef"] = _slots[5],
                ["OpenRefMethod"] = _slots[6],
                ["HiddenRefMethod"] = _slots[7],
                ["0u"] = NumberOf(_indexedParts[0]),
                ["0ul"] = NumberOf(_indexedParts[1]),
                ["0f"] = NumberOf(_indexedParts[2]),
                ["0d"] = NumberOf(_indexedParts[3]),
                ["OpenCall"] = OpenCall(1),
                ["HiddenCall"] = HiddenCall(1),
                ["OpenGetCall"] = OpenGetCall(1),
                ["HiddenGetCall"] = HiddenGetCall(1),
                ["OpenMethod"] = OpenMethod(1),
                ["HiddenMethod"] = HiddenMethod(1),
                ["OpenStaticMethod"] = OpenStaticMethod(1),
                ["HiddenStaticMethod"] = HiddenStaticMethod(1),
                ["OpenOptional"] = OpenOptional(1),
                ["HiddenOptional"] = HiddenOptional(1),
                ["OpenParams"] = OpenParams(1),
                ["HiddenParams"] = HiddenParams(1),
                ["OpenByRef"] = OpenByRef(ref openArgument),
                ["HiddenByRef"] = HiddenByRef(ref hiddenArgument),
                ["OpenGeneric"] = OpenGeneric(1),
                ["HiddenGeneric"] = HiddenGeneric(1),
                ["OpenSpan"] = OpenSpan(new[] { 1 }),
                ["HiddenSpan"] = HiddenSpan(new[] { 1 }),
                ["OpenExtension"] = this.OpenExtension(1),
                ["HiddenExtension"] = this.HiddenExtension(1),
                ["ExtensionOfHiddenClass"] = this.ExtensionOfHiddenClass(1),
                ["OpenEvent"] = OpenEvent?.GetInvocationList().Length ?? 0,
                ["HiddenEvent"] = HiddenEvent?.GetInvocationList().Length ?? 0,
                ["OpenStaticEvent"] = OpenStaticEvent?.GetInvocationList().Length ?? 0,
                ["HiddenStaticEvent"] = HiddenStaticEvent?.GetInvocationList().Length ?? 0,
                ["OpenKeptEvent"] = _openKept?.GetInvocationList().Length ?? 0,
                ["HiddenKeptEvent"] = _hiddenKept?.GetInvocationList().Length ?? 0,
            };
        }

        // Why NoInlining: tests edit this body and observe the new one through a direct call,
        // which an inlined copy at the call site would not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int InClosure(HotReloadMemberUseHost other)
        {
            return -1;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public async Task<int> InAsync(HotReloadMemberUseHost other)
        {
            await Task.CompletedTask;
            return -2;
        }

        private static int NumberOf(HotReloadMemberUsePart part)
        {
            return part == null ? -1 : part.Number;
        }
    }

    /// <summary>
    /// The object that the part properties of <see cref="HotReloadMemberUseHost"/> return.
    /// </summary>
    public sealed class HotReloadMemberUsePart
    {
        public HotReloadMemberUsePart(int number)
        {
            Number = number;
        }

        public int Number { get; set; }

        public HotReloadMemberUsePart Inner { get; set; }
    }

    /// <summary>
    /// A struct with members within and out of reach of other assemblies. No accessor can hold on to
    /// an instance of it.
    /// </summary>
    public struct HotReloadMemberUseValue
    {
        public event Action<int> OpenStructEvent;

        internal event Action<int> HiddenStructEvent;

        public int OpenNumber;

        internal int HiddenNumber;

        public int OpenDigits { get; set; }

        internal int HiddenDigits { get; set; }

        /// <summary>How many handlers the events of this value have together.</summary>
        public int HandlerCount =>
            (OpenStructEvent?.GetInvocationList().Length ?? 0) + (HiddenStructEvent?.GetInvocationList().Length ?? 0);

        public int OpenDouble(int value)
        {
            return 2 * value;
        }

        internal int HiddenDouble(int value)
        {
            return 2 * value;
        }
    }

    /// <summary>
    /// A generic class, whose members take the type parameter of a generic local function that uses
    /// them into their signature.
    /// </summary>
    public sealed class HotReloadMemberUseBox<T>
    {
        public event Action<int> OpenBoxEvent;

        internal event Action<int> HiddenBoxEvent;

        public event Action<T> OpenItemEvent;

        internal event Action<T> HiddenItemEvent;

        public T OpenBoxField;

        internal T HiddenBoxField;

        /// <summary>How many handlers the events of this box have, one decimal digit for each event.</summary>
        public int HandlerCount =>
            (OpenBoxEvent?.GetInvocationList().Length ?? 0) + (10 * (HiddenBoxEvent?.GetInvocationList().Length ?? 0))
            + (100 * (OpenItemEvent?.GetInvocationList().Length ?? 0)) + (1000 * (HiddenItemEvent?.GetInvocationList().Length ?? 0));

        /// <summary>
        /// A nested class, whose type has the type parameter on the type around it only.
        /// </summary>
        public sealed class Lid
        {
            public int OpenLidField;

            internal int HiddenLidField;
        }
    }

    /// <summary>
    /// A class that no accessor delegate can name.
    /// </summary>
    internal static class HotReloadMemberUseHiddenReader
    {
        public static int ReadInLambda => -4;
    }

    /// <summary>
    /// A list whose element can be counted from the end, within reach of other assemblies.
    /// </summary>
    public sealed class HotReloadMemberUseOpenTail
    {
        public int Last { get; private set; } = 7;

        public int Length => 1;

        public int this[int index]
        {
            get { return Last; }
            set { Last = value; }
        }
    }

    /// <summary>
    /// The same list with a getter that other assemblies cannot call.
    /// </summary>
    public sealed class HotReloadMemberUseHiddenGetTail
    {
        public int Last { get; private set; } = 7;

        public int Length => 1;

        public int this[int index]
        {
            internal get { return Last; }
            set { Last = value; }
        }
    }

    /// <summary>
    /// The same list with a setter that other assemblies cannot call.
    /// </summary>
    public sealed class HotReloadMemberUseHiddenSetTail
    {
        public int Last { get; private set; } = 7;

        public int Length => 1;

        public int this[int index]
        {
            get { return Last; }
            internal set { Last = value; }
        }
    }

    /// <summary>
    /// The same list with an indexer that other assemblies cannot call.
    /// </summary>
    public sealed class HotReloadMemberUseHiddenTail
    {
        public int Last { get; private set; } = 7;

        public int Length => 1;

        internal int this[int index]
        {
            get { return Last; }
            set { Last = value; }
        }
    }

    /// <summary>
    /// An interface with an event within reach of other assemblies and one that is not.
    /// </summary>
    public interface IHotReloadMemberUseCounted
    {
        event Action<int> OpenCounted;

        internal event Action<int> HiddenCounted;

        int OpenCountUp();

        internal int HiddenCountUp();
    }

    /// <summary>
    /// A struct that counts the subscriptions to its events, which shows whether they reached this
    /// value or a copy of it.
    /// </summary>
    public struct HotReloadMemberUseCountedValue : IHotReloadMemberUseCounted
    {
        public int Count { get; private set; }

        public event Action<int> OpenCounted
        {
            add { Count++; }
            remove { Count--; }
        }

        event Action<int> IHotReloadMemberUseCounted.HiddenCounted
        {
            add { Count++; }
            remove { Count--; }
        }

        public int OpenCountUp()
        {
            return ++Count;
        }

        int IHotReloadMemberUseCounted.HiddenCountUp()
        {
            return ++Count;
        }
    }

    /// <summary>
    /// A class that counts the subscriptions to its events.
    /// </summary>
    public sealed class HotReloadMemberUseCountedObject : IHotReloadMemberUseCounted
    {
        public int Count { get; private set; }

        public event Action<int> OpenCounted
        {
            add { Count++; }
            remove { Count--; }
        }

        event Action<int> IHotReloadMemberUseCounted.HiddenCounted
        {
            add { Count++; }
            remove { Count--; }
        }

        public int OpenCountUp()
        {
            return ++Count;
        }

        int IHotReloadMemberUseCounted.HiddenCountUp()
        {
            return ++Count;
        }
    }

    /// <summary>
    /// An interface with a private event and a getter with a body, the only code that can use it.
    /// </summary>
    public interface IHotReloadMemberUseDefault
    {
        int Subscriptions { get; set; }

        Func<int> Subscribe
        {
            get { return () => -3; }
        }

        private event Action<int> HiddenDefaultEvent
        {
            add { Subscriptions++; }
            remove { Subscriptions--; }
        }
    }

    /// <summary>
    /// Implements the interface without a getter of its own, so that the one with a body runs.
    /// </summary>
    public sealed class HotReloadMemberUseDefault : IHotReloadMemberUseDefault
    {
        public int Subscriptions { get; set; }
    }

    /// <summary>
    /// Extension methods for <see cref="HotReloadMemberUseHost"/>, within and out of reach of other
    /// assemblies.
    /// </summary>
    public static class HotReloadMemberUseExtensions
    {
        public static int OpenExtension(this HotReloadMemberUseHost host, int added)
        {
            return host.Seed + 71 + added;
        }

        internal static int HiddenExtension(this HotReloadMemberUseHost host, int added)
        {
            return host.Seed + 72 + added;
        }

        public static int OpenCountUpTwice(this IHotReloadMemberUseCounted counted)
        {
            counted.OpenCountUp();
            return counted.OpenCountUp();
        }

        internal static int HiddenCountUpTwice(this IHotReloadMemberUseCounted counted)
        {
            counted.OpenCountUp();
            return counted.OpenCountUp();
        }
    }

    /// <summary>
    /// A class out of reach of other assemblies, with an extension method that is not.
    /// </summary>
    internal static class HotReloadMemberUseHiddenExtensions
    {
        public static int ExtensionOfHiddenClass(this HotReloadMemberUseHost host, int added)
        {
            return host.Seed + 73 + added;
        }
    }
}
