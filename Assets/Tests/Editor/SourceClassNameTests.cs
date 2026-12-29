using System;
using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the names that connect compiled types with the classes the CLI finds in source code.
    /// </summary>
    public sealed class SourceClassNameTests
    {
        private const string ThisClass = "io.github.hatayama.UnityCliLoop.Tests.Editor.SourceClassNameTests";

        /// <summary>
        /// Verifies a type is named by the outermost type it is written in, without type parameters.
        /// </summary>
        [TestCase(typeof(SourceClassNameTests), ThisClass)]
        [TestCase(typeof(Nested), ThisClass)]
        [TestCase(typeof(Nested.Generic<>), ThisClass)]
        [TestCase(typeof(Nested.Generic<int>), ThisClass)]
        [TestCase(typeof(Dictionary<string, int>.Enumerator), "System.Collections.Generic.Dictionary")]
        public void Of_NamesTheOutermostType(Type type, string expected)
        {
            Assert.That(SourceClassName.Of(type), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies a type without a namespace has only its own name.
        /// </summary>
        [Test]
        public void Of_WithoutNamespace_IsTheBareName()
        {
            Assert.That(SourceClassName.Of(typeof(SourceClassNameTypeWithoutNamespace)), Is.EqualTo("SourceClassNameTypeWithoutNamespace"));
        }

        private static class Nested
        {
            public sealed class Generic<T>
            {
            }
        }
    }
}

internal sealed class SourceClassNameTypeWithoutNamespace
{
}
