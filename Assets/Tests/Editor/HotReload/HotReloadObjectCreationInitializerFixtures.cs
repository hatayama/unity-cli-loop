using System.Collections;
using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// A compiled host the object-creation tests add fields and properties to, with a nested type
    /// that only the host itself can name without its outer type.
    /// </summary>
    public class HotReloadObjectCreationHost
    {
        public sealed class Nested
        {
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Read()
        {
            return -1;
        }
    }

    /// <summary>
    /// A compiled base for a type that an edit adds.
    /// </summary>
    public class HotReloadObjectCreationNumbers
    {
        public static int Inherited = 1;
    }

    /// <summary>
    /// A public constructor on a type the shim assembly cannot name.
    /// </summary>
    internal sealed class HotReloadObjectCreationInternalType
    {
        public HotReloadObjectCreationInternalType()
        {
        }
    }

    /// <summary>
    /// A public type whose constructors differ in visibility, and which a reload can add to.
    /// </summary>
    public sealed class HotReloadObjectCreationRestrictedType
    {
        public int Number;

        public HotReloadObjectCreationRestrictedType()
        {
        }

        internal HotReloadObjectCreationRestrictedType(int number)
        {
            Number = number;
        }
    }

    /// <summary>
    /// A public nested type that a type argument on its outer type can make unnameable.
    /// </summary>
    public sealed class HotReloadObjectCreationGenericOuter<T>
    {
        public sealed class Inner
        {
        }
    }

    /// <summary>
    /// A public generic type whose constructor spells its parameter with the type parameter, which
    /// a creation of a constructed form binds with the type argument instead.
    /// </summary>
    public sealed class HotReloadObjectCreationGenericBox<T>
    {
        public HotReloadObjectCreationGenericBox(T value)
        {
        }
    }

    /// <summary>
    /// A public collection whose Add the shim assembly cannot call, which a collection initializer
    /// binds without naming it.
    /// </summary>
    public sealed class HotReloadObjectCreationInternalAdd : IEnumerable
    {
        internal void Add(int value)
        {
        }

        internal void Add(System.Text.StringBuilder value)
        {
        }

        public IEnumerator GetEnumerator()
        {
            return new int[0].GetEnumerator();
        }
    }
}
