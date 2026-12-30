using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Callers of <see cref="HotReloadInlinedBodyFixture.Probe"/> in every shape a compiled method
    /// takes. Each is NoInlining, so the copy of the probe sits in that very method and not in the
    /// test that calls it.
    /// </summary>
    internal class HotReloadInlinedCallerFixture
    {
        private readonly int _fromConstructor;
        private int _fromSetter;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal HotReloadInlinedCallerFixture()
        {
            _fromConstructor = HotReloadInlinedBodyFixture.Probe;
        }

        internal int FromConstructor => _fromConstructor;

        internal static Func<int> Lambda { get; } = () => HotReloadInlinedBodyFixture.Probe;

        internal int Getter
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get { return HotReloadInlinedBodyFixture.Probe; }
        }

        internal int Setter
        {
            get { return _fromSetter; }
            [MethodImpl(MethodImplOptions.NoInlining)]
            set { _fromSetter = value + HotReloadInlinedBodyFixture.Probe; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Static()
        {
            return HotReloadInlinedBodyFixture.Probe;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int Instance()
        {
            return HotReloadInlinedBodyFixture.Probe;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal virtual int Virtual()
        {
            return HotReloadInlinedBodyFixture.Probe;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal Func<int> Closure(int offset)
        {
            return () => HotReloadInlinedBodyFixture.Probe + offset;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int LocalFunction(int offset)
        {
            return Local();

            [MethodImpl(MethodImplOptions.NoInlining)]
            int Local()
            {
                return HotReloadInlinedBodyFixture.Probe + offset;
            }
        }

        internal static IEnumerator<int> Iterator()
        {
            yield return HotReloadInlinedBodyFixture.Probe;
            yield return HotReloadInlinedBodyFixture.Probe;
        }

        internal static async Task<int> Async()
        {
            await Task.CompletedTask;
            return HotReloadInlinedBodyFixture.Probe;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int TryCatchFinally(string text)
        {
            int result = 0;
            try
            {
                result = int.Parse(text);
            }
            catch (FormatException)
            {
                result = HotReloadInlinedBodyFixture.Probe;
            }
            finally
            {
                result += 0;
            }

            return result;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int Switch(string text)
        {
            switch (text)
            {
                case "a": return 100;
                case "b": return 200;
                case "c": return 300;
                case "d": return 400;
                case "e": return 500;
                case "f": return 600;
                case "g": return 700;
                case "probe": return HotReloadInlinedBodyFixture.Probe;
                default: return 0;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void ByReference(ref int first, out int second, in int third)
        {
            first = HotReloadInlinedBodyFixture.Probe;
            second = first + third;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal HotReloadInlinedLargeStruct LargeStruct(int offset)
        {
            return new HotReloadInlinedLargeStruct
            {
                First = HotReloadInlinedBodyFixture.Probe,
                Second = offset,
                Third = 3,
                Fourth = 4,
                Fifth = 5
            };
        }

        /// <summary>A nested type, whose compiled and reflected names are written differently.</summary>
        internal static class Nested
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static int Read()
            {
                return HotReloadInlinedBodyFixture.Probe;
            }
        }
    }

    /// <summary>Overrides a caller, so the override is reached through the virtual table.</summary>
    internal sealed class HotReloadInlinedDerivedCallerFixture : HotReloadInlinedCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal override int Virtual()
        {
            return base.Virtual() + HotReloadInlinedBodyFixture.Probe;
        }
    }

    /// <summary>Larger than two registers, so it comes back through a return buffer.</summary>
    internal struct HotReloadInlinedLargeStruct
    {
        internal long First;
        internal long Second;
        internal long Third;
        internal long Fourth;
        internal long Fifth;
    }

    /// <summary>A caller declared on a value type, whose <c>this</c> is a reference to the value.</summary>
    internal struct HotReloadInlinedStructCallerFixture : IEnumerable
    {
        internal int Seen;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int Read()
        {
            Seen = HotReloadInlinedBodyFixture.Probe;
            return Seen;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        IEnumerator IEnumerable.GetEnumerator()
        {
            return new[] { HotReloadInlinedBodyFixture.Probe }.GetEnumerator();
        }
    }

    /// <summary>
    /// A caller reached through two more short bodies, so the JIT copies the probe into a method
    /// that never names it.
    /// </summary>
    internal static class HotReloadInlinedChainFixture
    {
        private static int Middle => HotReloadInlinedBodyFixture.ChainProbe;

        private static int Outer => Middle;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read()
        {
            return Outer;
        }
    }

    /// <summary>
    /// A caller Harmony refuses because it is compiled once per type argument.
    /// </summary>
    internal static class HotReloadInlinedGenericCallerFixture<T>
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read()
        {
            return HotReloadInlinedBodyFixture.StuckCallerProbe;
        }
    }

    /// <summary>
    /// A caller Harmony accepts and then fails to emit, because of its exception filter.
    /// </summary>
    internal static class HotReloadInlinedFilterCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read(string text)
        {
            int result = 0;
            try
            {
                result = int.Parse(text);
            }
            catch (FormatException exception) when (exception.Message != null)
            {
                result = HotReloadInlinedBodyFixture.StuckCallerProbe;
            }
            finally
            {
                result += 0;
            }

            return result;
        }
    }

    /// <summary>
    /// A caller that takes a lock its replacement would not take.
    /// </summary>
    internal static class HotReloadInlinedSynchronizedCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.Synchronized)]
        internal static int Read()
        {
            return HotReloadInlinedBodyFixture.StuckCallerProbe;
        }
    }

    /// <summary>
    /// A caller of the same body that can be rebuilt, so that a caller that cannot does not stop it.
    /// </summary>
    internal static class HotReloadInlinedCallerBesideStuckOnesFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read()
        {
            return HotReloadInlinedBodyFixture.StuckCallerProbe;
        }
    }

    /// <summary>One caller that holds copies of two bodies.</summary>
    internal static class HotReloadInlinedTwoBodiesFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read()
        {
            return HotReloadInlinedBodyFixture.FirstOfTwoProbes + HotReloadInlinedBodyFixture.SecondOfTwoProbes;
        }
    }

    /// <summary>A caller of a body that is too long to be copied unless it is marked.</summary>
    internal static class HotReloadInlinedMarkedCallerFixture
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Read()
        {
            return HotReloadInlinedBodyFixture.MarkedProbe(0);
        }
    }
}
