using System;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// An enum with the name of one inside of the class.
    /// </summary>
    public enum HotReloadUnimplementedPartialKind
    {
        None
    }

    /// <summary>
    /// The part whose bodies the tests edit. No part implements the partial method declared here.
    /// </summary>
    public partial class HotReloadUnimplementedPartialHost
    {
        private int _number = 1;

        partial void DeclaredHere(ref int number);

        partial void ImplementedElsewhere(ref int number);

        partial void DeletedHere(ref int number) { number += 60; }

        partial void Overloaded(ref int number) { number += 80; }

        partial void Overloaded(ref long number);

        partial void Overloaded(ref long number) { number += 81; }

        private partial void Required(ref int number);

        private partial void Required(ref int number) { number += 91; }

        partial void Nested(HotReloadUnimplementedPartialKind kind, ref int number);

        partial void Nested(HotReloadUnimplementedPartialKind kind, ref int number) { number += 92; }

        partial void GloballyNamed(HotReloadGlobalAlias builder, ref int number);

        partial void GloballyNamed(HotReloadGlobalAlias builder, ref int number) { number += 93; }

        private void Ordinary(ref int number) { number += 90; }

        public int Run()
        {
            return -1;
        }

        public int Value
        {
            get { return -2; }
            set { _number = -3; }
        }

        public Task<int> RunAsync()
        {
            return Task.FromResult(-4);
        }

        public int Number()
        {
            return _number;
        }
    }
}
