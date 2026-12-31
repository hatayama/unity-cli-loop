using System.IO;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers artifact output isolation without creating files during planning.
    /// </summary>
    public class HotReloadIntroducedTypeArtifactPathFactoryTests
    {
        // Leaves a project path of 150 characters below the 260 a Windows path may have.
        private const int LongestLengthBelowTheProjectRoot = 109;

        /// <summary>
        /// Verifies that separate preparation attempts receive different assembly names and retain
        /// the DLL/PDB pair beneath the introduced-types lifetime directory.
        /// </summary>
        [Test]
        public void Create_SeparateBatches_UsesUniqueAssemblyAndPairedPaths()
        {
            HotReloadIntroducedTypeArtifactPathFactory factory =
                new HotReloadIntroducedTypeArtifactPathFactory("project", "session");

            HotReloadIntroducedTypeArtifactPaths first = factory.Create();
            HotReloadIntroducedTypeArtifactPaths second = factory.Create();

            Assert.That(first.AssemblyName, Is.Not.EqualTo(second.AssemblyName));
            Assert.That(first.DllPath, Does.Contain("IntroducedTypes"));
            Assert.That(first.DllPath, Does.EndWith(first.AssemblyName + ".dll"));
            Assert.That(first.PdbPath, Does.EndWith(first.AssemblyName + ".pdb"));
            Assert.That(first.SourcePath, Does.EndWith(first.AssemblyName + ".cs"));
            Assert.That(first.AssemblyFullName, Does.StartWith(first.AssemblyName + ", Version=0.0.0.0"));
        }

        /// <summary>
        /// Verifies the paths of the assembly, which code outside the compile opens too, stay short below
        /// the project root, because Windows refuses a path of 260 characters or more.
        /// </summary>
        [Test]
        public void Create_KeepsTheAssemblysPathsShortBelowTheProjectRoot()
        {
            const string projectRoot = "project";
            HotReloadIntroducedTypeArtifactPaths paths = new HotReloadIntroducedTypeArtifactPathFactory(
                projectRoot,
                HotReloadIntroducedTypeSessionId.Create()).Create();

            Assert.That(paths.DllPath.Length - projectRoot.Length, Is.LessThanOrEqualTo(LongestLengthBelowTheProjectRoot), paths.DllPath);
            Assert.That(paths.PdbPath.Length - projectRoot.Length, Is.LessThanOrEqualTo(LongestLengthBelowTheProjectRoot), paths.PdbPath);
        }

        /// <summary>
        /// Verifies the sources of one batch get different paths in the batch's own directory.
        /// </summary>
        [Test]
        public void CreateSourcePath_DifferentOrdinals_NamesDifferentFilesInTheBatchDirectory()
        {
            HotReloadIntroducedTypeArtifactPaths paths =
                new HotReloadIntroducedTypeArtifactPathFactory("project", "session").Create();

            string first = paths.CreateSourcePath(0);
            string second = paths.CreateSourcePath(1);

            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(Path.GetDirectoryName(first), Is.EqualTo(paths.DirectoryPath));
            Assert.That(Path.GetDirectoryName(second), Is.EqualTo(paths.DirectoryPath));
        }
    }
}
