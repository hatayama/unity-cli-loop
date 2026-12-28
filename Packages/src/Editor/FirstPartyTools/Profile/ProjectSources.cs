using System;
using System.Collections.Generic;
using System.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using PackageSource = UnityEditor.PackageManager.PackageSource;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Knows the source files that belong to the project: those in Assets, and those of packages that are developed with it.
    /// Packages from a registry are the code of others, and generated code, such as a uloop snippet, is nobody's.
    /// </summary>
    internal sealed class ProjectSources
    {
        private readonly string _projectRoot;
        private readonly IReadOnlyList<ScriptPackageRoot> _packages;
        private readonly string[] _folders;

        /// <param name="packages">The packages that are developed with the project.</param>
        internal ProjectSources(string projectRoot, IReadOnlyList<ScriptPackageRoot> packages)
        {
            if (string.IsNullOrEmpty(projectRoot))
            {
                throw new ArgumentException("The project root is needed for project-relative paths.", nameof(projectRoot));
            }

            _projectRoot = projectRoot;
            _packages = packages ?? throw new ArgumentNullException(nameof(packages));
            _folders = packages.Select(package => package.AssetPath + "/").Prepend("Assets/").ToArray();
        }

        /// <summary>
        /// Returns the sources of the open project. Must be called on the main thread.
        /// </summary>
        internal static ProjectSources Read()
        {
            ScriptPackageRoot[] packages = PackageInfo.GetAllRegisteredPackages()
                .Where(package => package.source == PackageSource.Embedded || package.source == PackageSource.Local)
                .Select(package => new ScriptPackageRoot(package.resolvedPath, package.assetPath))
                .ToArray();
            return new ProjectSources(UnityCliLoopPathResolver.GetProjectRoot(), packages);
        }

        /// <summary>
        /// Returns the path that leads to the file from the project folder, absolute for a package outside of it, or null
        /// when the file does not belong to the project.
        /// </summary>
        /// <param name="compiledPath">The path as Unity or the compiler names it.</param>
        internal string FindPath(string compiledPath)
        {
            if (string.IsNullOrEmpty(compiledPath))
            {
                return null;
            }

            string assetPath = ScriptPathNormalizer.ToAssetPath(compiledPath, _projectRoot, _packages);
            return _folders.Any(folder => assetPath.StartsWith(folder, StringComparison.Ordinal))
                ? ScriptPathNormalizer.ToPhysicalProjectRelative(
                    assetPath, _projectRoot, _packages, ScriptPathNormalizer.PathComparison)
                : null;
        }
    }
}
