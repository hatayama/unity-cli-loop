namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// The class that the tests add an extension method to, in a file of its own.
    /// </summary>
    public static class HotReloadCompilerCalledExtensions
    {
        public static int Label(this HotReloadCompilerCalledBase value)
        {
            return 1;
        }

        public static int Label(this System.Array values)
        {
            return 1;
        }

        internal static int Tag(this HotReloadCompilerCalledHost value)
        {
            return 1;
        }

        public static int Doubled(this int number)
        {
            return number * 2;
        }
    }
}
