using System;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers the names of the rewritten reference copies: that they stay short, differ between builds,
    /// and are told apart from the copies of other assemblies.
    /// </summary>
    public class HotReloadReferenceCopyNameTests
    {
        // Leaves a project path of 115 characters below the 260 a Windows path may have.
        private const int LongestLengthBelowTheProjectRoot = 144;

        private const int LongAssemblyNameLength = 64;

        /// <summary>
        /// Verifies the path of a copy, the temporary file it is written through included, stays short
        /// below the project root for an assembly with a long name.
        /// </summary>
        [TestCase(HotReloadConstants.PublicizedRefsRelativeDirectory)]
        [TestCase(HotReloadConstants.PublicizedExternalRefsRelativeDirectory)]
        [TestCase(HotReloadConstants.InternalsExposedRefsRelativeDirectory)]
        public void Create_LongAssemblyName_KeepsThePathShortBelowTheProjectRoot(string relativeDirectory)
        {
            string assemblyName = new string('a', LongAssemblyNameLength);

            string path = "/" + relativeDirectory + "/"
                + HotReloadReferenceCopyName.Create(assemblyName, Guid.NewGuid())
                + HotReloadCacheFile.TemporarySuffix;

            Assert.That(path.Length, Is.LessThanOrEqualTo(LongestLengthBelowTheProjectRoot), path);
        }

        /// <summary>
        /// Verifies two builds of one assembly get different names, and one build always the same.
        /// </summary>
        [Test]
        public void Create_NamesEachBuildDifferently()
        {
            Guid mvid = new Guid("0123456789abcdef0123456789abcdef");
            Guid otherMvid = new Guid("0123456789abcdee0123456789abcdef");

            string name = HotReloadReferenceCopyName.Create("Fixture", mvid);

            Assert.That(name, Is.EqualTo(HotReloadReferenceCopyName.Create("Fixture", mvid)));
            Assert.That(name, Is.Not.EqualTo(HotReloadReferenceCopyName.Create("Fixture", otherMvid)));
        }

        /// <summary>
        /// Verifies which listed files count as a copy of the assembly "Fixture": those of this version
        /// and of earlier ones, their temporary files, and none of an assembly whose name only starts the
        /// same.
        /// </summary>
        [TestCase("Fixture-0123456789abcdef.dll", true)]
        [TestCase("Fixture-0123456789ABCDEF.dll", true)]
        [TestCase("Fixture-0123456789abcdef0123456789abcdef.dll", true)]
        [TestCase("Fixture-0123456789abcdef.dll.tmp", true)]
        [TestCase("Fixture-0123456789abcdef0123456789abcdef.dll.tmp-0123456789abcdef0123456789abcdef", true)]
        [TestCase("Fixture-0123456789abcdef", false)]
        [TestCase("Fixture-0123456789abcdef.Tools-0123456789abcdef.dll", false)]
        [TestCase("Fixture-0123456789abcdef.dll.Tools-0123456789abcdef.dll", false)]
        [TestCase("Fixture-.dll", false)]
        [TestCase("Fixture-Sibling.dll", false)]
        [TestCase("Fixture-SiblingAssembly1.dll", false)]
        [TestCase("Fixture-Sibling-0123456789abcdef.dll", false)]
        [TestCase("Fixture-Sibling-0123456789abcdef0123456789abcdef.dll", false)]
        public void IsCopyOf_TellsCopiesFromFilesOfOtherAssemblies(string fileName, bool expected)
        {
            Assert.That(HotReloadReferenceCopyName.IsCopyOf("Fixture", "cache/" + fileName), Is.EqualTo(expected));
        }
    }
}
