using System;
using System.Collections;
using System.Collections.Generic;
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

    /// <summary>
    /// A collection, in a file that the tests do not pass, whose Add says which member used it.
    /// </summary>
    public sealed class HotReloadCallerNameOtherList : IEnumerable
    {
        public string Said { get; private set; }

        internal void Add(int item, [CallerMemberName] string name = "")
        {
            Said = item + name;
        }

        public IEnumerator GetEnumerator()
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// A scope, in a file that the tests do not pass, whose end says which member used it.
    /// </summary>
    public readonly ref struct HotReloadCallerNameOtherScope
    {
        private readonly List<string> _said;

        public HotReloadCallerNameOtherScope(List<string> said)
        {
            _said = said;
        }

        internal void Dispose([CallerMemberName] string name = "")
        {
            _said.Add(name);
        }
    }
}
