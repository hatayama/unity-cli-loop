using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the source behind compiled code, through the debug information the Mono runtime of the Editor holds.
    /// Why not the Profiler API: ResolveMethodInfo gives the first line of the method for every address in it, and
    /// ResolveItemCallstack returns the text of one stack for every item.
    /// </summary>
    internal static class ManagedCodeLine
    {
#if UNITY_EDITOR_WIN
        private const string MonoLibrary = "mono-2.0-bdwgc";
#else
        private const string MonoLibrary = "__Internal";
#endif

        /// <summary>
        /// Returns the source file and line of the call that returns to <paramref name="returnAddress"/>, or null when the
        /// runtime does not know them. The address must be of code compiled in the current domain.
        /// </summary>
        internal static (string file, int line)? Find(ulong returnAddress)
        {
            return AskRuntime(() => FindInRuntime(returnAddress));
        }

        /// <summary>
        /// Returns where the method starts that holds the call that returns to <paramref name="returnAddress"/>, or zero when
        /// the address is not in compiled code.
        /// </summary>
        internal static long FindCodeStart(ulong returnAddress)
        {
            return AskRuntime(() =>
            {
                IntPtr code = mono_jit_info_table_find(mono_domain_get(), new IntPtr((long)returnAddress - 1));
                return code == IntPtr.Zero ? 0L : mono_jit_info_get_code_start(code).ToInt64();
            });
        }

        /// <summary>
        /// Returns the source file of a method, or null when the runtime does not know it.
        /// </summary>
        internal static string FindSourceFile(MethodBase method)
        {
            return AskRuntime(() =>
            {
                // Asking for the pointer compiles a method that has not run yet. The end of the code always belongs to a line;
                // what comes before the first statement does not.
                IntPtr start = method.MethodHandle.GetFunctionPointer();
                IntPtr code = mono_jit_info_table_find(mono_domain_get(), start);
                return code == IntPtr.Zero
                    ? null
                    : FindInRuntime((ulong)(start.ToInt64() + mono_jit_info_get_code_size(code)))?.file;
            });
        }

        private static T AskRuntime<T>(Func<T> ask)
        {
            try
            {
                return ask();
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                // Another runtime, or a platform that names it differently. The place is then shown without its line.
                return default;
            }
        }

        private static (string file, int line)? FindInRuntime(ulong returnAddress)
        {
            // The address after a call can already belong to the next line.
            long address = (long)returnAddress - 1;
            IntPtr domain = mono_domain_get();
            IntPtr code = mono_jit_info_table_find(domain, new IntPtr(address));
            if (code == IntPtr.Zero)
            {
                return null;
            }

            uint offset = (uint)(address - mono_jit_info_get_code_start(code).ToInt64());
            IntPtr location = mono_debug_lookup_source_location(mono_jit_info_get_method(code), offset, domain);
            if (location == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                SourceLocation source = Marshal.PtrToStructure<SourceLocation>(location);
                string file = Marshal.PtrToStringUTF8(source.File);
                return file == null ? ((string file, int line)?)null : (file, (int)source.Row);
            }
            finally
            {
                mono_debug_free_source_location(location);
            }
        }

        // The first fields of MonoDebugSourceLocation in mono/metadata/mono-debug.h. Only a pointer to it is passed around.
        [StructLayout(LayoutKind.Sequential)]
        private struct SourceLocation
        {
            internal IntPtr File;
            internal uint Row;
        }

        [DllImport(MonoLibrary)]
        private static extern IntPtr mono_domain_get();

        [DllImport(MonoLibrary)]
        private static extern IntPtr mono_jit_info_table_find(IntPtr domain, IntPtr address);

        [DllImport(MonoLibrary)]
        private static extern IntPtr mono_jit_info_get_method(IntPtr code);

        [DllImport(MonoLibrary)]
        private static extern IntPtr mono_jit_info_get_code_start(IntPtr code);

        [DllImport(MonoLibrary)]
        private static extern int mono_jit_info_get_code_size(IntPtr code);

        [DllImport(MonoLibrary)]
        private static extern IntPtr mono_debug_lookup_source_location(IntPtr method, uint offset, IntPtr domain);

        [DllImport(MonoLibrary)]
        private static extern void mono_debug_free_source_location(IntPtr location);
    }
}
