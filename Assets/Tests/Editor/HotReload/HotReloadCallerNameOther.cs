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

        public static string ChosenInside([CallerMemberName] string name = "", int number = 0)
        {
            return "optional " + name;
        }

        internal static string ChosenInside(string name)
        {
            return "required";
        }

        public static string PickedInside(object item)
        {
            return "public";
        }

        internal static string PickedInside(string item, [CallerMemberName] string name = "")
        {
            return item + name;
        }

        internal static string NameInsideOn(this int item, [CallerMemberName] string name = "")
        {
            return item + name;
        }
    }
}
