using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Members, in a file that the tests do not pass, that say which member used them.
    /// </summary>
    public static class HotReloadCallerNameOther
    {
        internal static string NameInside([CallerMemberName] string name = "")
        {
            return name;
        }

        internal static string NameInsideOn(this int item, [CallerMemberName] string name = "")
        {
            return item + name;
        }
    }
}
