using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A method that the class below overrides and calls through 'base'.
    /// </summary>
    public class HotReloadConditionalCallBase
    {
        public int Sum { get; protected set; }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public virtual void NoteBase(int number)
        {
            Sum += number;
        }
    }

    /// <summary>
    /// Methods that the compiler calls only where the symbol is defined. The project does not define
    /// it; a test defines it at the top of the file.
    /// </summary>
    public class HotReloadConditionalCallHost : HotReloadConditionalCallBase
    {
        public int Counted { get; private set; }

        public int Asked { get; private set; }

        public HotReloadConditionalCallHost Self
        {
            get
            {
                Asked++;
                return this;
            }
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public void Note(int number)
        {
            Sum += number;
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        private void NoteHidden(int number)
        {
            Sum += number;
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        [Conditional("UNITY_EDITOR")]
        private void NoteInEditor(int number)
        {
            Sum += number;
        }

        [Conditional(HotReloadConditionalCallUnpassed.EditorSymbol)]
        private void NoteInTheNamedEditor(int number)
        {
            Sum += number;
        }

        public void Keep(int number)
        {
            Sum += number;
        }

        public int Count()
        {
            Counted++;
            return 5;
        }

        public int Run()
        {
            return -1;
        }
    }

    /// <summary>
    /// The extension method that the compiler calls only where the symbol is defined.
    /// </summary>
    internal static class HotReloadConditionalCallExtensions
    {
        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void NoteFromOutside(this HotReloadConditionalCallHost host, int number)
        {
            host.Keep(number);
        }
    }
    /// <summary>
    /// Keeps a better match that is conditional to itself, in the file that the tests edit.
    /// </summary>
    public static class HotReloadConditionalCallSink
    {
        public static void Send(object value)
        {
        }

        public static void SendOne()
        {
            Send(1);
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        private static void Send(int value)
        {
        }
    }
}
