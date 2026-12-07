using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using Mono.Cecil;
using Mono.Cecil.Cil;
using Debug = UnityEngine.Debug;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Resolves a file:line against an active hot-reload shim generation (bytes + PDB),
    /// choosing transplant chain-join vs shim-direct patching.
    /// </summary>
    internal static class SourcePausePointShimResolver
    {
        public static SourcePausePointShimResolution Resolve(
            HotReloadShimFileLookup lookup,
            string normalizedFilePath,
            int line,
            string methodFilter = null,
            SourcePausePointSnapshotTiming snapshotTiming = SourcePausePointSnapshotTiming.PreLine)
        {
            Debug.Assert(lookup != null, "lookup must not be null.");
            Debug.Assert(!string.IsNullOrEmpty(normalizedFilePath), "normalizedFilePath must not be empty.");
            Debug.Assert(line > 0, "line must be a positive 1-based line number.");

            HotReloadShimMethodLookup methodEntry = FindMethodEntryForLine(lookup, line, methodFilter);
            if (methodEntry == null)
            {
                return SourcePausePointShimResolution.NotInPatchedMethod();
            }

            // Why a distinct Kind: fallback compile backends can omit PDB bytes; ReadSymbols
            // against an empty stream throws. Enable still falls through to the compiled
            // resolver, but must not claim patched methods resolve against the edited file.
            if (lookup.PdbBytes == null || lookup.PdbBytes.Length == 0)
            {
                return SourcePausePointShimResolution.PatchedMethodPdbUnavailable(methodEntry.OriginalMethod);
            }

            using MemoryStream assemblyStream = new MemoryStream(lookup.AssemblyBytes, writable: false);
            using MemoryStream pdbStream = new MemoryStream(lookup.PdbBytes, writable: false);

            ReaderParameters readerParameters = new ReaderParameters
            {
                InMemory = true,
                ReadSymbols = true,
                SymbolReaderProvider = new PortablePdbReaderProvider(),
                SymbolStream = pdbStream
            };

            using AssemblyDefinition assemblyDefinition =
                AssemblyDefinition.ReadAssembly(assemblyStream, readerParameters);

            (MethodDefinition containingMethod, SequencePoint sequencePoint) =
                FindClosestSequencePointInMethodRange(
                    assemblyDefinition.MainModule,
                    methodEntry.ShimMethod,
                    normalizedFilePath,
                    line,
                    methodEntry.SourceEndLine);

            if (containingMethod == null)
            {
                string displayName =
                    methodEntry.OriginalMethod.DeclaringType?.Name
                    + "."
                    + methodEntry.OriginalMethod.Name;
                return SourcePausePointShimResolution.NoStatementInPatchedMethod(
                    methodEntry.OriginalMethod,
                    "No executable statement at or after line " + line
                    + " inside the hot-reload patched method '" + displayName
                    + "'. Line numbers follow the source the patch was compiled from.");
            }

            if (!SourcePausePointInjectionSiteLocator.TryLocate(
                    containingMethod,
                    sequencePoint,
                    snapshotTiming,
                    out int instructionIndex,
                    out int scopeOffset))
            {
                return SourcePausePointShimResolution.NoStatementInPatchedMethod(
                    methodEntry.OriginalMethod,
                    string.Format(
                        SourcePausePointConstants.PostLineAlwaysThrowsMessageFormat,
                        sequencePoint.StartLine,
                        normalizedFilePath));
            }

            List<SourcePausePointLocalVariable> locals =
                SourcePausePointCaptureEligibility.CollectCapturableLocals(containingMethod, scopeOffset);
            // Why fallback: observed during PR-3 development — shim PDBs with #line can place the
            // return sequence point after lexical local scopes close, so in-scope collection is
            // empty while named locals still exist in the method debug info.
            if (locals.Count == 0)
            {
                locals = SourcePausePointCaptureEligibility.CollectAllCapturableLocals(containingMethod);
            }

            int containingToken = containingMethod.MetadataToken.ToInt32();
            int shimToken = methodEntry.ShimMethod.MetadataToken;
            bool isShimMethodBody = containingToken == shimToken;

            if (isShimMethodBody && !methodEntry.IsDelegation)
            {
                List<SourcePausePointParameter> parameters =
                    SourcePausePointCaptureEligibility.CollectParametersFromReflection(
                        methodEntry.OriginalMethod,
                        skipFirstParameter: false);
                List<string> notCapturableVariables =
                    SourcePausePointCaptureEligibility.CollectNotCapturableParametersFromReflection(
                        methodEntry.OriginalMethod,
                        skipFirstParameter: false);
                return SourcePausePointShimResolution.TransplantChainJoin(
                    methodEntry.OriginalMethod,
                    methodEntry.ShimMethod,
                    instructionIndex,
                    snapshotTiming,
                    sequencePoint.StartLine,
                    locals,
                    parameters,
                    notCapturableVariables,
                    methodEntry.SourceStartLine,
                    methodEntry.SourceEndLine);
            }

            MethodBase targetMethod =
                lookup.LoadedAssembly.ManifestModule.ResolveMethod(containingToken);
            bool instanceFromFirstArgument =
                isShimMethodBody
                && methodEntry.IsDelegation
                && !methodEntry.OriginalMethod.IsStatic;
            List<SourcePausePointParameter> shimParameters =
                SourcePausePointCaptureEligibility.CollectParametersFromReflection(
                    targetMethod,
                    skipFirstParameter: instanceFromFirstArgument);
            List<string> shimNotCapturableVariables =
                SourcePausePointCaptureEligibility.CollectNotCapturableParametersFromReflection(
                    targetMethod,
                    skipFirstParameter: instanceFromFirstArgument);

            return SourcePausePointShimResolution.ShimDirect(
                targetMethod,
                methodEntry.OriginalMethod,
                instructionIndex,
                snapshotTiming,
                sequencePoint.StartLine,
                locals,
                shimParameters,
                shimNotCapturableVariables,
                instanceFromFirstArgument,
                methodEntry.SourceStartLine,
                methodEntry.SourceEndLine);
        }

        private static HotReloadShimMethodLookup FindMethodEntryForLine(
            HotReloadShimFileLookup lookup,
            int line,
            string methodFilter)
        {
            foreach (HotReloadShimMethodLookup method in lookup.Methods)
            {
                if (line < method.SourceStartLine || line > method.SourceEndLine)
                {
                    continue;
                }

                if (!OriginalMethodMatchesFilter(methodFilter, method.OriginalMethod))
                {
                    continue;
                }

                return method;
            }

            return null;
        }

        private static bool OriginalMethodMatchesFilter(string methodFilter, MethodBase originalMethod)
        {
            Debug.Assert(originalMethod != null, "originalMethod must not be null.");
            Type declaringType = originalMethod.DeclaringType;
            string declaringTypeName = declaringType != null ? declaringType.Name : "?";
            string nestedOuterTypeName =
                declaringType != null && declaringType.DeclaringType != null
                    ? declaringType.DeclaringType.Name
                    : null;
            return SourcePausePointResolver.MethodMatchesFilter(
                methodFilter,
                originalMethod.Name,
                declaringTypeName,
                nestedOuterTypeName);
        }

        private static (MethodDefinition method, SequencePoint sequencePoint)
            FindClosestSequencePointInMethodRange(
                ModuleDefinition module,
                MethodBase shimMethod,
                string normalizedFilePath,
                int line,
                int sourceEndLine)
        {
            MethodDefinition bestMethod = null;
            SequencePoint bestSequencePoint = null;

            foreach (MethodDefinition method in SourcePausePointResolver.EnumerateMethodsInModule(module))
            {
                // Why only the entry's own shim: the closing brace of the shim declared above maps
                // onto the next source line, so a module-wide search can pick that other method's
                // shim for a one-line method directly below it and arm the wrong member.
                if (!IsOwnedByShimMethod(method, shimMethod))
                {
                    continue;
                }

                SequencePoint sequencePoint = SourcePausePointCecilSequencePointSelector.SelectInMethod(
                    method,
                    normalizedFilePath,
                    line,
                    sourceEndLine);
                if (sequencePoint == null)
                {
                    continue;
                }

                if (bestSequencePoint == null || sequencePoint.StartLine < bestSequencePoint.StartLine)
                {
                    bestMethod = method;
                    bestSequencePoint = sequencePoint;
                }
            }

            return (bestMethod, bestSequencePoint);
        }

        // What: whether a method is the shim method itself or a compiler-generated body of it
        // (lambda, local function, async or iterator state machine), which carries
        // "<ShimMethodName>" in its own name or in a nested declaring type's name.
        private static bool IsOwnedByShimMethod(MethodDefinition method, MethodBase shimMethod)
        {
            if (method.MetadataToken.ToInt32() == shimMethod.MetadataToken)
            {
                return true;
            }

            TypeDefinition outermost = method.DeclaringType;
            while (outermost.DeclaringType != null)
            {
                outermost = outermost.DeclaringType;
            }

            // Why compare top-level types: Cecil nests with '/' and reflection with '+', but a
            // top-level type spells the same in both.
            Type shimOutermost = shimMethod.DeclaringType;
            while (shimOutermost.DeclaringType != null)
            {
                shimOutermost = shimOutermost.DeclaringType;
            }

            if (outermost.FullName != shimOutermost.FullName)
            {
                return false;
            }

            string marker = "<" + shimMethod.Name + ">";
            if (method.Name.Contains(marker, StringComparison.Ordinal))
            {
                return true;
            }

            for (TypeDefinition type = method.DeclaringType; type != outermost; type = type.DeclaringType)
            {
                if (type.Name.Contains(marker, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
