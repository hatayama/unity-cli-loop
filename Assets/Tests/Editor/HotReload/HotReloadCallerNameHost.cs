using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    public delegate string HotReloadCallerNameCall([CallerMemberName] string name = "");

    /// <summary>
    /// Members that say which member used them.
    /// </summary>
    public static class HotReloadCallerNameTargets
    {
        public static string NameOf([CallerMemberName] string name = "")
        {
            return name;
        }

        public static string NameAfter(int number, string text = "none", [CallerMemberName] string name = "")
        {
            return number + text + name;
        }

        public static string PickedOf([CallerMemberName] object name = null)
        {
            return "object " + name;
        }

        public static string PickedOf(string name)
        {
            return "string " + name;
        }

        public static string ChosenOf([CallerMemberName] string name = "", int number = 0)
        {
            return "optional";
        }

        public static string ChosenOf(string name)
        {
            return "required";
        }

        public static object ObjectOf([CallerMemberName] object name = null)
        {
            return name;
        }

        public static string NameOn(this int item, [CallerMemberName] string name = "")
        {
            return item + name;
        }

        public static string ChosenOn(this int item, [CallerMemberName] string name = "", int number = 0)
        {
            return "optional";
        }

        public static string ChosenOn(this int item, string name)
        {
            return "required";
        }

        public static string NameOnRef(this ref int item, [CallerMemberName] string name = "")
        {
            return item + name;
        }

        public static string NameOnIn(this in int item, [CallerMemberName] string name = "")
        {
            return item + name;
        }

        public static string NameOn(this string item, string text, [CallerMemberName] string name = "")
        {
            return item + text + name;
        }

        public static string NameOn(this string item, int number)
        {
            return item + number;
        }
    }

    /// <summary>
    /// A class whose construction and indexer say which member used them.
    /// </summary>
    public sealed class HotReloadCallerNameMade
    {
        public HotReloadCallerNameMade([CallerMemberName] string name = "")
        {
            Name = name;
        }

        public string Name { get; }

        public int Number { get; set; }

        public string this[int index, [CallerMemberName] string name = ""]
        {
            get { return index + name; }
        }
    }

    /// <summary>
    /// A class whose constructor and indexer have an overload that giving the name would choose.
    /// </summary>
    public sealed class HotReloadCallerNameChosen
    {
        public HotReloadCallerNameChosen([CallerMemberName] string name = "", int number = 0)
        {
            Kind = "optional";
        }

        public HotReloadCallerNameChosen(string name)
        {
            Kind = "required";
        }

        public string Kind { get; }

        public string this[int index, [CallerMemberName] string name = "", int number = 0] => "optional";

        public string this[int index, string name] => "required";

        public string Call([CallerMemberName] string name = "", int number = 0)
        {
            return "optional";
        }

        public string Call(string name)
        {
            return "required";
        }
    }

    /// <summary>
    /// An interface to implement explicitly.
    /// </summary>
    public interface IHotReloadCallerNameRunner<T>
    {
        string RunExplicitly();
    }

    /// <summary>
    /// The class whose bodies the tests edit.
    /// </summary>
    public sealed class HotReloadCallerNameHost : IHotReloadCallerNameRunner<Task<string>>
    {
        public string Said { get; private set; }

        public string Run()
        {
            return "compiled Run";
        }

        string IHotReloadCallerNameRunner<Task<string>>.RunExplicitly()
        {
            return "compiled RunExplicitly";
        }

        public Task<string> RunAsync()
        {
            return Task.FromResult("compiled RunAsync");
        }

        public string Title
        {
            get { return "compiled get"; }
            set { Said = "compiled set"; }
        }

        public string this[int index]
        {
            get { return "compiled item"; }
        }
    }
}
