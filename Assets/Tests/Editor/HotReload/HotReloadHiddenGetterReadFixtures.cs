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
        private HotReloadHiddenGetterReadPart _part = new HotReloadHiddenGetterReadPart();

        private List<int> _items = new List<int>();

        // Why public setters beside the hidden getters: only the getter is out of reach, so judging
        // a use as a write, or by the whole property, would find nothing to refuse.
        public HotReloadHiddenGetterReadPart Part
        {
            private get { return _part; }
            set { _part = value; }
        }

        public List<int> Items
        {
            private get { return _items; }
            set { _items = value; }
        }

        public HotReloadHiddenGetterReadPart this[long index]
        {
            private get { return _part; }
            set { _part = value; }
        }

        private int this[int index] => index;

        public int this[string text] => text.Length;

        public HotReloadHiddenGetterReadPart OpenPart
        {
            get { return _part; }
            set { _part = value; }
        }

        public HotReloadHiddenGetterReadPart PartWithoutSetter => _part;

        public int PartNumber => _part.Number;

        public int ItemSum => _items.Count == 0 ? 0 : _items[0];

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReadHiddenIndexer()
        {
            HotReloadHiddenGetterReadHost other = this;
            Func<int> read = () => other?[7101] ?? 0;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReadIndexerWithHiddenGetter()
        {
            HotReloadHiddenGetterReadHost other = this;
            Func<int> read = () => (other?[0L].Number ?? 0) + 7151;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReadOpenIndexer()
        {
            HotReloadHiddenGetterReadHost other = this;
            Func<int> read = () => (other?["four"] ?? 0) + 7201;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenPart()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Part = { Number = 7301 } };
            return make().PartNumber;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenItems()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Items = { 7401 } };
            return make().ItemSum;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenIndexedPart()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { [0L] = { Number = 7501 } };
            return make().PartNumber;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenPartWithNothing()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Part = { } };
            Func<int> read = () => make().PartNumber + 7601;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillHiddenPartWithNothingFurtherIn()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { Part = { Inner = { } } };
            Func<int> read = () => make().PartNumber + 7651;
            return read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillPartWithoutSetter()
        {
            Func<HotReloadHiddenGetterReadHost> make = () => new HotReloadHiddenGetterReadHost { PartWithoutSetter = { Number = 7801 } };
            return make().PartNumber;
        }

        // Why the private field read: it alone sends the closure to the accessor rewrite, which
        // judges the initializer and the indexer beside it once more.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FillOpenPartBesideAHiddenRead()
        {
            Func<HotReloadHiddenGetterReadHost> make = () =>
                new HotReloadHiddenGetterReadHost { OpenPart = { Number = (this?["four"] ?? 0) + 7701 + _part.Number } };
            return make().PartNumber;
        }
    }

    /// <summary>
    /// What a nested initializer of <see cref="HotReloadHiddenGetterReadHost"/> fills.
    /// </summary>
    public sealed class HotReloadHiddenGetterReadPart
    {
        public int Number { get; set; }

        public HotReloadHiddenGetterReadPart Inner { get; set; }
    }
}
