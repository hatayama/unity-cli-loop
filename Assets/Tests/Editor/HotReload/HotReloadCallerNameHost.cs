using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

using static io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadCallerNameTargets;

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
            return "optional " + name;
        }

        public static string ChosenOf(string name)
        {
            return "required";
        }

        public static string EitherOf([CallerMemberName] string name = "", int number = 0)
        {
            return "first " + name;
        }

        public static string EitherOf(string name, bool flag = false)
        {
            return "second " + name;
        }

        public static string RunExplicitly([CallerMemberName] string name = "")
        {
            return "static " + name;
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
            return "optional " + name;
        }

        public static string ChosenOn(this int item, string name)
        {
            return "required";
        }

        public static string ChosenInTwo(this int item, [CallerMemberName] string name = "", int number = 0)
        {
            return "optional " + name;
        }

        public static string NameOnDynamic(this int item, [CallerMemberName] dynamic name = null)
        {
            return item + (string)name;
        }

        public static string OnRef(this ref int item)
        {
            return "extension";
        }

        public static string OnRef(long number, [CallerMemberName] string name = "")
        {
            return "no extension";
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
    /// A second class with an extension method of the same name.
    /// </summary>
    public static class HotReloadCallerNameSecondTargets
    {
        public static string ChosenInTwo(this int item, string name)
        {
            return "required";
        }
    }

    /// <summary>
    /// A collection whose members, called by the compiler, say which member used them.
    /// </summary>
    public sealed class HotReloadCallerNameList : IEnumerable
    {
        public string Said { get; private set; }

        public int this[int index, [CallerMemberName] string name = ""]
        {
            set { Said = index + name + value; }
        }

        public void Add(int item, [CallerMemberName] string name = "")
        {
            Said = item + name;
        }

        public string Select(Func<int, int> selector, [CallerMemberName] string name = "")
        {
            return selector(1) + name;
        }

        public IEnumerator GetEnumerator()
        {
            throw new NotSupportedException();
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

        public static HotReloadCallerNameMade Make([CallerMemberName] string name = "")
        {
            return new HotReloadCallerNameMade(name);
        }

        public string this[int index, [CallerMemberName] string name = ""]
        {
            get { return index + name; }
        }
    }

    /// <summary>
    /// A class whose members have an overload that giving the name would choose.
    /// </summary>
    public sealed class HotReloadCallerNameChosen
    {
        public HotReloadCallerNameChosen([CallerMemberName] string name = "", int number = 0)
        {
            Kind = "optional " + name;
        }

        public HotReloadCallerNameChosen(string name)
        {
            Kind = "required";
        }

        public string Kind { get; }

        public string this[int index, [CallerMemberName] string name = "", int number = 0] => "optional " + name;

        public string this[int index, string name] => "required";

        public string Call([CallerMemberName] string name = "", int number = 0)
        {
            return "optional " + name;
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

        string System();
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

        string IHotReloadCallerNameRunner<Task<string>>.System()
        {
            return "compiled System";
        }

        public override string ToString()
        {
            return "compiled ToString";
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
