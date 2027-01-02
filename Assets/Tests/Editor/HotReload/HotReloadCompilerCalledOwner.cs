namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Hides what the compiler calls behind methods of the same assembly only.
    /// </summary>
    public class HotReloadCompilerCalledInternally : HotReloadCompilerCalledBase
    {
        internal new int Mark = 80;

        internal new int Length => 60;

        internal new static int Kind()
        {
            return 2;
        }

        internal new void Deconstruct(out int first, out int second)
        {
            first = 10;
            second = 20;
        }

        internal new void Add(int number)
        {
            Sum += number * 10;
        }

        protected int Kept()
        {
            return 90;
        }

        public int Own()
        {
            return 7;
        }
    }

    /// <summary>
    /// Has methods with the names of what the compiler calls, for itself only.
    /// </summary>
    public class HotReloadCompilerCalledPrivately : HotReloadCompilerCalledBase
    {
        public int AddTenTimes(int number)
        {
            Add(number);
            Deconstruct(out int first, out int second);
            return Sum + first + second;
        }

        private new void Deconstruct(out int first, out int second)
        {
            first = 10;
            second = 20;
        }

        private new void Add(int number)
        {
            Sum += number * 10;
        }
    }

    /// <summary>
    /// Hands out the classes, in a file that no reload of the tests is given.
    /// </summary>
    public class HotReloadCompilerCalledOwner
    {
        public HotReloadCompilerCalledHost Host { get; } = new HotReloadCompilerCalledHost();

        public HotReloadCompilerCalledInternally Internally { get; } = new HotReloadCompilerCalledInternally();

        public HotReloadCompilerCalledPrivately Privately { get; } = new HotReloadCompilerCalledPrivately();
    }
}
