using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Compiled host whose getters only its own code may call, and whose methods read through them
    /// in a closure without naming a getter: after a null check, and in a nested initializer. Each
    /// 4-digit token is unique in this file and is the value the tests edit.
    /// </summary>
    public sealed class HotReloadHiddenGetterReadHost
    {
        private readonly List<int> _items = new List<int>();

        private HotReloadHiddenGetterReadPart _part = new HotReloadHiddenGetterReadPart();

        // Why a public setter: only the getter is out of reach, so judging the use as a write
        // would find nothing to refuse.
        public HotReloadHiddenGetterReadPart Part
        {
            private get { return _part; }
            set { _part = value; }
        }

        public HotReloadHiddenGetterReadPart OpenPart => _part;

        private List<int> Items => _items;

        public List<int> OpenItems => _items;

        private int this[int index] => index + 1;

        public int this[string text] => text.Length;

        public HotReloadHiddenGetterReadPart this[long index]
        {
            private get { return _part; }
            set { _part = value; }
        }

        public int PartNumber => _part.Number;

        public int ItemCount => _items.Count;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReadHiddenIndexer(HotReloadHiddenGetterReadHost other)
        {
            Func<int> read = () => other?[7101] ?? 0;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReadOpenIndexer(HotReloadHiddenGetterReadHost other)
        {
            Func<int> read = () => (other?["7201"] ?? 0) + 7211;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenPart()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Part = { Number = 7301 } };
            return make().PartNumber;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillOpenPart()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { OpenPart = { Number = 7401 } };
            return make().PartNumber;
        }

        // Why the private field read: it alone sends the closure to the accessor rewrite, which
        // judges the initializer and the indexer beside it once more.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillOpenPartBesideAHiddenRead()
        {
            Func<HotReloadHiddenGetterReadHost> make = () =>
                new HotReloadHiddenGetterReadHost { OpenPart = { Number = (this?["77"] ?? 0) + 7701 + _items.Count } };
            return make().PartNumber;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenItems()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Items = { 7501 } };
            return make()._items[0];
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenIndexedPart()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { [0L] = { Number = 7601 } };
            return make().PartNumber;
        }
    }

    /// <summary>
    /// What a nested initializer of <see cref="HotReloadHiddenGetterReadHost"/> fills.
    /// </summary>
    public sealed class HotReloadHiddenGetterReadPart
    {
        public int Number { get; set; }
    }
}
