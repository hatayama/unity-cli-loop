// Members short enough for Mono to inline them into a dynamic-code snippet. Every snippet gets a class of its own,
// because Mono never again inlines a method that was patched once in the domain. The classes are public, because a
// snippet compiles into an assembly of its own.
namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Holds the members one snippet of the test calls; their value tells the classes apart in this file.
    /// </summary>
    public sealed class HotReloadStatementSnippetFixture
    {
        public static int StaticValue()
        {
            return 1;
        }

        public int InstanceValue()
        {
            return 1;
        }

        public int PropertyValue => 1;
    }

    /// <summary>
    /// Holds the members one snippet of the test calls; their value tells the classes apart in this file.
    /// </summary>
    public sealed class HotReloadDeclaredTypeSnippetFixture
    {
        public static int StaticValue()
        {
            return 10;
        }

        public int InstanceValue()
        {
            return 10;
        }

        public int PropertyValue => 10;
    }

    /// <summary>
    /// Holds the members one snippet of the test calls; their value tells the classes apart in this file.
    /// </summary>
    public sealed class HotReloadClassSnippetFixture
    {
        public static int StaticValue()
        {
            return 100;
        }

        public int InstanceValue()
        {
            return 100;
        }

        public int PropertyValue => 100;
    }
}
