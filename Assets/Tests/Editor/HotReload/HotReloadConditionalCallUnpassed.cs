using System.Diagnostics;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Members of a file that no reload of the tests is given. What is internal here, hot reload knows
    /// only from the compiled assembly.
    /// </summary>
    public static class HotReloadConditionalCallUnpassed
    {
        internal const string EditorSymbol = "UNITY_EDITOR";

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Note(HotReloadConditionalCallHost host, int number)
        {
            host.Keep(number);
        }

        public static void Note(HotReloadConditionalCallHost host, string text)
        {
            host.Keep(text.Length);
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Take(int number)
        {
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Put(HotReloadConditionalCallHost host, long number)
        {
        }

        public static void Put(HotReloadConditionalCallHost host, int number)
        {
            host.Keep(number);
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Swap(HotReloadConditionalCallHost host, object other)
        {
        }

        public static void Swap(HotReloadConditionalCallHost host, HotReloadConditionalCallHost other)
        {
            host.Keep(5);
        }

        public static void Send(object value)
        {
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Send(string text)
        {
        }

        public static object Make(object value)
        {
            return Make(1);
        }

        private static string Make(int value)
        {
            return string.Empty;
        }

        public static HotReloadConditionalCallHost Another()
        {
            return new HotReloadConditionalCallHost();
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        public static void Weigh(long number)
        {
        }

        internal static void Weigh(int number)
        {
        }

        [Conditional("ULOOP_CONDITIONAL_CALL_TEST")]
        internal static void NoteInternal(HotReloadConditionalCallHost host, int number)
        {
            host.Keep(number);
        }
    }
}
