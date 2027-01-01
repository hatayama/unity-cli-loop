using System;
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
    /// Every member starts at 7, so a use shows in the value it reads or in <see cref="Sum"/>.
    /// </remarks>
    public sealed class HotReloadMemberUseHost
    {
        public const int OpenConst = 7;

        private const int HiddenConst = 7;

        private readonly int[] _slots = { 7 };

        public int OpenField = 7;

        private int HiddenField = 7;

        public event Action<int> OpenEvent;

        private event Action<int> HiddenEvent;

        public HotReloadMemberUseHost()
        {
        }

        public HotReloadMemberUseHost(int open)
        {
        }

        private HotReloadMemberUseHost(char hidden)
        {
        }

        public int Open { get; set; } = 7;

        public int HiddenGet { private get; set; } = 7;

        public int HiddenSet { get; private set; } = 7;

        private int Hidden { get; set; } = 7;

        public HotReloadMemberUsePart OpenPart { get; set; } = new HotReloadMemberUsePart();

        public HotReloadMemberUsePart HiddenGetPart { private get; set; } = new HotReloadMemberUsePart();

        public HotReloadMemberUsePart HiddenSetPart { get; private set; } = new HotReloadMemberUsePart();

        private HotReloadMemberUsePart HiddenPart { get; set; } = new HotReloadMemberUsePart();

        public HotReloadMemberUseHost Self => this;

        // Why a key type for each: the overloads tell the four ways of being reachable apart.
        public int this[int open]
        {
            get { return _slots[0]; }
            set { _slots[0] = value; }
        }

        public int this[long hiddenGet]
        {
            private get { return _slots[0]; }
            set { _slots[0] = value; }
        }

        public int this[string hiddenSet]
        {
            get { return _slots[0]; }
            private set { _slots[0] = value; }
        }

        private int this[char hidden]
        {
            get { return _slots[0]; }
            set { _slots[0] = value; }
        }

        public int OpenMethod(int added)
        {
            return 7 + added;
        }

        private int HiddenMethod(int added)
        {
            return 7 + added;
        }

        public static int OpenStaticMethod(int added)
        {
            return 7 + added;
        }

        private static int HiddenStaticMethod(int added)
        {
            return 7 + added;
        }

        public int Sum()
        {
            return OpenField + HiddenField + Open + HiddenGet + HiddenSet + Hidden + _slots[0]
                + OpenPart.Number + HiddenGetPart.Number + HiddenSetPart.Number + HiddenPart.Number;
        }

        /// <summary>
        /// Raises both events, which other types cannot do.
        /// </summary>
        public void Raise(int value)
        {
            OpenEvent?.Invoke(value);
            HiddenEvent?.Invoke(value);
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
    }

    /// <summary>
    /// Extension methods for <see cref="HotReloadMemberUseHost"/>, within and out of reach of other
    /// assemblies.
    /// </summary>
    public static class HotReloadMemberUseExtensions
    {
        public static int OpenExtension(this HotReloadMemberUseHost host, int added)
        {
            return host.OpenField + added;
        }

        internal static int HiddenExtension(this HotReloadMemberUseHost host, int added)
        {
            return host.OpenField + added;
        }
    }

    /// <summary>
    /// The object that the part properties of <see cref="HotReloadMemberUseHost"/> return.
    /// </summary>
    public sealed class HotReloadMemberUsePart
    {
        public int Number { get; set; } = 7;
    }
}
