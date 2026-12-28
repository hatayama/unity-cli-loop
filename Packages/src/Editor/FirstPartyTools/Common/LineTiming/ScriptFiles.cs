using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Knows which loaded assemblies Unity compiled from the project's scripts, and where they and their source files are.
    /// </summary>
    internal sealed class ScriptFiles
    {
        private readonly string _projectRoot = UnityCliLoopPathResolver.GetProjectRoot();
        private readonly CompiledAssemblyLayout _layout;
        private readonly IReadOnlyList<ScriptPackageRoot> _packageRoots = ScriptPackageRoots.ReadCurrent();

        internal ScriptFiles()
        {
            _layout = CompiledAssemblyLayout.Resolve(_projectRoot);
        }

        /// <summary>
        /// Whether Unity compiled the assembly from scripts. The code of a hot reload is not compiled that way.
        /// </summary>
        internal bool IsCompiled(Assembly assembly)
        {
            return !assembly.IsDynamic && File.Exists(GetAssemblyPath(assembly));
        }

        internal string GetAssemblyPath(Assembly assembly)
        {
            return _layout.DllPath(assembly.GetName().Name);
        }

        internal string GetSymbolPath(Assembly assembly)
        {
            return _layout.PdbPath(assembly.GetName().Name);
        }

        /// <summary>
        /// Returns the types the scripts declare.
        /// </summary>
        internal IReadOnlyCollection<Type> FindTypes()
        {
            HashSet<Assembly> assemblies = new HashSet<Assembly>(AppDomain.CurrentDomain.GetAssemblies().Where(IsCompiled));
            return new HashSet<Type>(TypeCache.GetTypesDerivedFrom<object>().Where(type => assemblies.Contains(type.Assembly)));
        }

        /// <summary>
        /// Returns the path of a source file as Unity names it, for example <c>Assets/Spawner.cs</c>.
        /// </summary>
        /// <param name="compiledPath">The path as the compiler recorded it.</param>
        internal string GetAssetPath(string compiledPath)
        {
            return ScriptPathNormalizer.ToAssetPath(compiledPath, _projectRoot, _packageRoots);
        }

        /// <summary>
        /// Returns the path that leads to the file from the project folder. For a package it can differ from the asset path,
        /// and it is absolute when the package is outside the project.
        /// </summary>
        internal string GetPathOnDisk(string assetPath)
        {
            return ScriptPathNormalizer.ToPhysicalProjectRelative(
                assetPath, _projectRoot, _packageRoots, ScriptPathNormalizer.PathComparison);
        }

        /// <summary>
        /// Returns the content of a source file as it is now, or null when it does not exist.
        /// </summary>
        internal byte[] ReadSource(string pathOnDisk)
        {
            string path = Path.Combine(_projectRoot, pathOnDisk);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
    }
}
