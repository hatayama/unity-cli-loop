using System.Collections.Generic;
using System.IO;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for which file a type notice counts as declaring a refused type: the file is
    /// not live as a whole, and it needs no missing-baseline warning, as its notice already asks for a
    /// compile.
    /// </summary>
    public class HotReloadIntroducedTypeOutcomeSinkTests
    {
        private const string AssemblyName = "UnityCLILoop.Tests.Editor.HotReload";
        private const string OwnerPath = "Assets/Example.cs";

        /// <summary>
        /// Verifies that a notice about a declaration in its owner file stays with that file, in the
        /// words of the warning.
        /// </summary>
        [Test]
        public void AppendNotices_DeclarationNotice_StaysWithTheOwnerFile()
        {
            HotReloadGroupFile owner = CreateFile(OwnerPath);

            HotReloadIntroducedTypeOutcomeSink.AppendNotices(
                new[] { owner },
                new[] { new HotReloadIntroducedTypeNotice(OwnerPath, "refused", namesDeclaration: true, refusedTypeMetadataName: null) });

            Assert.That(owner.RefusedTypeNotices, Is.EqualTo(new[] { OwnerPath + ": refused" }));
            Assert.That(owner.Sinks.Warnings, Is.EqualTo(owner.RefusedTypeNotices));
            Assert.That(owner.DeclaresRefusedIntroducedType, Is.True);
        }

        /// <summary>
        /// Verifies that a run-scoped notice, which the worker attaches to every file it parsed,
        /// is not counted against its owner file: that file may declare no type at all, and still
        /// needs its missing-baseline warning.
        /// </summary>
        [Test]
        public void AppendNotices_RunScopedNotice_IsNotCountedAgainstTheOwnerFile()
        {
            HotReloadGroupFile owner = CreateFile(OwnerPath);

            HotReloadIntroducedTypeOutcomeSink.AppendNotices(
                new[] { owner },
                new[] { new HotReloadIntroducedTypeNotice(OwnerPath, "run scoped", namesDeclaration: false, refusedTypeMetadataName: null) });

            Assert.That(
                owner.Sinks.Warnings,
                Has.Member(OwnerPath + ": run scoped"),
                "The notice itself must still reach the owner file.");
            Assert.That(owner.RefusedTypeNotices, Is.Empty);
            Assert.That(owner.DeclaresRefusedIntroducedType, Is.False);
        }

        private static HotReloadGroupFile CreateFile(string projectRelativePath)
        {
            return new HotReloadGroupFile(
                projectRelativePath,
                projectRelativePath,
                projectRelativePath,
                AssemblyName,
                FindCompilationAssembly(),
                HotReloadTypeHome.ScriptAssembliesUnderProject(ProjectRoot, AssemblyName),
                ProjectRoot,
                new HotReloadFileSinks(new List<string>(), null, new HotReloadRunStaleSignatureWarnings()));
        }

        private static string ProjectRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static UnityCompilationAssembly FindCompilationAssembly()
        {
            UnityCompilationAssembly assembly = HotReloadCompilationAssemblies.FindByName(AssemblyName);
            Assert.That(assembly, Is.Not.Null, "The test assembly must be a compilation assembly.");
            return assembly;
        }
    }
}
