using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using Mono.Cecil;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the loaded methods whose compiled body calls a method. Main thread only, like the scan
    /// behind it.
    /// </summary>
    internal sealed class HotReloadLoadedCallerFinder
    {
        private readonly string _projectRoot;
        private readonly CompiledAssemblyLayout _layout;
        private readonly Dictionary<string, HotReloadLoadedAssemblyResolution> _assembliesByName =
            new Dictionary<string, HotReloadLoadedAssemblyResolution>(StringComparer.Ordinal);

        internal HotReloadLoadedCallerFinder(string projectRoot)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");

            _projectRoot = projectRoot;
            _layout = CompiledAssemblyLayout.Resolve(projectRoot);
        }

        /// <summary>
        /// Returns the callers of <paramref name="methods"/>, and the callers of each of those that
        /// <paramref name="follow"/> accepts, and so on. Each pair of a caller and what it calls comes
        /// once. A method that only takes the address of another is no caller.
        /// </summary>
        internal IReadOnlyList<HotReloadLoadedCall> Find(
            IReadOnlyCollection<MethodBase> methods,
            Func<MethodBase, bool> follow)
        {
            Debug.Assert(methods != null, "methods must not be null.");
            Debug.Assert(follow != null, "follow must not be null.");

            List<HotReloadLoadedCall> found = new List<HotReloadLoadedCall>();
            HashSet<MethodBase> searched = new HashSet<MethodBase>(methods);
            IReadOnlyCollection<MethodBase> level = methods;
            while (level.Count > 0)
            {
                List<HotReloadLoadedCall> calls = FindDirectCalls(level);
                found.AddRange(calls);
                List<MethodBase> nextLevel = new List<MethodBase>();
                foreach (HotReloadLoadedCall call in calls)
                {
                    if (call.Caller != null && follow(call.Caller) && searched.Add(call.Caller))
                    {
                        nextLevel.Add(call.Caller);
                    }
                }

                level = nextLevel;
            }

            return found;
        }

        private List<HotReloadLoadedCall> FindDirectCalls(IReadOnlyCollection<MethodBase> methods)
        {
            List<MethodBase> targets = new List<MethodBase>(methods.Count);
            List<HotReloadCompiledMethodIdentity> identities = new List<HotReloadCompiledMethodIdentity>(methods.Count);
            foreach (MethodBase method in methods)
            {
                MethodDefinition definition = FindCompiledDefinition(method);
                if (definition != null)
                {
                    targets.Add(method);
                    identities.Add(BuildIdentity(method, definition));
                }
            }

            List<HotReloadLoadedCall> calls = new List<HotReloadLoadedCall>();
            HashSet<(MethodDefinition Caller, int TargetIndex)> seen =
                new HashSet<(MethodDefinition Caller, int TargetIndex)>();
            HotReloadCallSiteScanner.VisitCallSites(
                _projectRoot,
                identities.ToArray(),
                null,
                (assemblyName, compiled, callSite, targetIndex) =>
                {
                    if (callSite.IsFunctionPointerLoad
                        || RunsOnlyOnce(callSite.Caller)
                        || !seen.Add((callSite.Caller, targetIndex)))
                    {
                        return;
                    }

                    HotReloadLoadedAssemblyResolution assembly = ResolveAssembly(assemblyName, compiled);
                    // An assembly that is not loaded runs no code, so it holds no caller.
                    if (assembly.State == HotReloadLoadedAssemblyState.NotLoaded)
                    {
                        return;
                    }

                    // The assembly is null when it was compiled again after it was loaded: a token
                    // of the new build would name some other method of the loaded one.
                    MethodBase caller = assembly.Assembly?.ManifestModule.ResolveMethod(
                        callSite.Caller.MetadataToken.ToInt32());
                    calls.Add(new HotReloadLoadedCall(
                        targets[targetIndex],
                        caller,
                        BuildLabel(HotReloadCallSiteScanner.ResolveReportedCaller(callSite.Caller, compiled.LogicalOwners))));
                });
            return calls;
        }

        // Null when no compiled assembly on disk describes the method: hot reload brought its type
        // in, so no compiled code calls it, or its assembly was compiled again after it was loaded,
        // and that build takes over with the next domain reload.
        private MethodDefinition FindCompiledDefinition(MethodBase method)
        {
            string dllPath = _layout.DllPath(method.Module.Assembly.GetName().Name);
            if (!File.Exists(dllPath))
            {
                return null;
            }

            ModuleDefinition module = HotReloadCompiledCallSiteCache.Shared.GetOrLoad(dllPath).Module;
            return module.Mvid == method.Module.ModuleVersionId
                ? (MethodDefinition)module.LookupToken(method.MetadataToken)
                : null;
        }

        // Such a method has run already, or it is not compiled yet. Neither can hold on to a body.
        private static bool RunsOnlyOnce(MethodDefinition method)
        {
            return method.IsConstructor && method.IsStatic;
        }

        private HotReloadLoadedAssemblyResolution ResolveAssembly(
            string assemblyName,
            HotReloadCompiledCallSiteCache.Entry compiled)
        {
            if (!_assembliesByName.TryGetValue(assemblyName, out HotReloadLoadedAssemblyResolution assembly))
            {
                assembly = HotReloadTypeHome.ScriptAssemblies(assemblyName, _layout.DllPath(assemblyName))
                    .ResolveLoadedAssembly(compiled.Module.Mvid.ToString());
                _assembliesByName.Add(assemblyName, assembly);
            }

            return assembly;
        }

        // Why from the compiled definition rather than from reflection: the scan compares the names
        // metadata holds, and reflection does not show every part of them (the modifier of an `in`
        // parameter, for one).
        private static HotReloadCompiledMethodIdentity BuildIdentity(MethodBase method, MethodDefinition definition)
        {
            return new HotReloadCompiledMethodIdentity(
                method.Module.Assembly.GetName().Name,
                new HotReloadMetadataTypeName(definition.DeclaringType.FullName),
                definition.Name,
                ListParameterTypeFullNames(definition),
                definition.GenericParameters.Count);
        }

        private static string BuildLabel(MethodDefinition method)
        {
            return HotReloadMethodKeys.FormatMethodLabelParts(
                new HotReloadMetadataTypeName(method.DeclaringType.FullName),
                method.Name,
                ListParameterTypeFullNames(method),
                method.GenericParameters.Count);
        }

        private static string[] ListParameterTypeFullNames(MethodDefinition method)
        {
            string[] names = new string[method.Parameters.Count];
            for (int index = 0; index < names.Length; index++)
            {
                names[index] = method.Parameters[index].ParameterType.FullName;
            }

            return names;
        }
    }
}
