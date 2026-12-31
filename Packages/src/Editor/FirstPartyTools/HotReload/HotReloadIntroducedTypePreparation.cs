using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Compiles the types one run introduces into a retained artifact before the transform run, so
    /// the transform and the shim compilation can bind them from a loaded assembly instead of the
    /// edited source that still declares them.
    /// </summary>
    internal static class HotReloadIntroducedTypePreparation
    {
        // The artifact directory has to stay unique per domain, or a second reload would emit over
        // the assembly files a loaded artifact of this domain still maps.
        private static readonly string SessionId = HotReloadIntroducedTypeSessionId.Create();

        /// <summary>
        /// Deletes the artifacts that earlier domains left and the reference-cache copies made from
        /// them. Nothing in a later domain loads them, since the registry that knew them died with
        /// their domain; this domain's session stays whatever it already holds.
        /// </summary>
        public static void SweepArtifactsOfEarlierDomains(string projectRoot)
        {
            new HotReloadIntroducedTypeArtifactSweeper(projectRoot, SessionId).Sweep();
        }

        public static async Task<HotReloadIntroducedTypePreparationResult> PrepareAsync(
            HotReloadGroupStageCollaborators collaborators,
            IReadOnlyList<HotReloadGroupFile> files,
            TransformWorkerInputDto transformInput,
            CancellationToken ct)
        {
            Debug.Assert(collaborators != null, "collaborators must not be null.");
            Debug.Assert(files != null && files.Count > 0, "A group must hold a file.");
            Debug.Assert(transformInput != null, "The preparation reuses the transform input.");

            TransformWorkerClientResult prepareResult = await collaborators.TransformWorkerClient.RunAsync(
                BuildPrepareInput(transformInput),
                ct).ConfigureAwait(false);
            if (!prepareResult.Success)
            {
                return HotReloadIntroducedTypePreparationResult.WorkerFailure(
                    "Introduced-type preparation failed: " + prepareResult.ErrorMessage);
            }

            MarkFilesDeclaringIntroducedTypes(files, prepareResult.Output);

            // Why collected before the refusals are answered: one preparation covers every
            // declaration of the group, so what it observed about the declarations it did not
            // refuse is still true and a refusal that returned first would drop it.
            List<HotReloadIntroducedTypeOutcome> alreadyActiveTypes =
                CollectAlreadyActiveTypes(prepareResult.Output);
            List<HotReloadIntroducedTypeNotice> notices = CollectNotices(prepareResult.Output);
            Dictionary<string, string[]> declarationDriftWarnings =
                CollectDeclarationDriftWarnings(prepareResult.Output);
            List<HotReloadIntroducedTypeOutcome> refusedDeclarations = CollectRedefinedTypeFailures(
                prepareResult.Output,
                transformInput.targetAssemblyName);
            if (refusedDeclarations.Count > 0)
            {
                return HotReloadIntroducedTypePreparationResult.TypeFailures(
                    refusedDeclarations,
                    alreadyActiveTypes,
                    notices,
                    declarationDriftWarnings);
            }

            List<HotReloadIntroducedTypeDescriptor> descriptors = CollectDescriptors(prepareResult.Output);
            if (descriptors.Count == 0)
            {
                return HotReloadIntroducedTypePreparationResult.NoIntroducedTypes(alreadyActiveTypes, notices);
            }

            List<HotReloadIntroducedTypeOutcome> doubleDeclarations =
                CollectDoubleDeclaredTypeFailures(descriptors, transformInput.targetAssemblyName);
            if (doubleDeclarations.Count > 0)
            {
                return HotReloadIntroducedTypePreparationResult.TypeFailures(
                    doubleDeclarations,
                    alreadyActiveTypes,
                    notices,
                    declarationDriftWarnings);
            }

            HotReloadIntroducedTypeCompilerResult compileResult = await CompileArtifactAsync(
                    collaborators,
                    files[0],
                    descriptors,
                    transformInput,
                    ct)
                .ConfigureAwait(false);
            if (!compileResult.Success)
            {
                return HotReloadIntroducedTypePreparationResult.TypeFailures(
                    HotReloadIntroducedTypeCompileFailureOutcomes.Build(
                        compileResult,
                        descriptors,
                        transformInput.targetAssemblyName,
                        CollectAddedMemberNames(collaborators.Domain, prepareResult.Output)),
                    alreadyActiveTypes,
                    notices,
                    declarationDriftWarnings);
            }

            return HotReloadIntroducedTypePreparationResult.WithPrepared(
                new HotReloadPreparedIntroducedTypes(
                    compileResult.Artifact,
                    CollectOwnerSourceHashes(prepareResult.Output, descriptors)),
                alreadyActiveTypes,
                notices);
        }

        /// <summary>
        /// Compiles the declarations into one artifact against the internals of the target assembly
        /// when the grant can let the loaded artifact reach them, and against the raw references
        /// otherwise.
        /// </summary>
        /// <remarks>
        /// Why references that cannot be exposed fail as a compilation: the declarations are no
        /// more introduced than when the compiler rejects them, so they get the same rows. Why
        /// the exposure is decided here and not by what the source uses: only a compilation can
        /// tell, and one that failed against the raw references would have to be run again.
        /// </remarks>
        private static async Task<HotReloadIntroducedTypeCompilerResult> CompileArtifactAsync(
            HotReloadGroupStageCollaborators collaborators,
            HotReloadGroupFile firstFile,
            IReadOnlyList<HotReloadIntroducedTypeDescriptor> descriptors,
            TransformWorkerInputDto transformInput,
            CancellationToken ct)
        {
            // Why the main thread: an exposing build writes its reference copies through Unity APIs.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            HotReloadArtifactCompileReferences references = HotReloadIntroducedTypeArtifactReferenceBuilder.Build(
                transformInput,
                firstFile.Home,
                collaborators.Domain,
                firstFile.ProjectRoot,
                HotReloadResolverSearchDirectories.Collect(firstFile.ProjectRoot, firstFile.CompilationAssembly),
                collaborators.InternalAccessGrant.IsAvailable);
            if (!references.Success)
            {
                return HotReloadIntroducedTypeCompilerResult.Failure(references.ErrorMessage);
            }

            HotReloadIntroducedTypeArtifactPaths paths =
                new HotReloadIntroducedTypeArtifactPathFactory(firstFile.ProjectRoot, SessionId).Create();
            return await new HotReloadIntroducedTypeCompiler(
                    new HotReloadRoslynCompilerEnvironment(),
                    collaborators.InternalAccessGrant)
                .CompileAsync(
                    HotReloadIntroducedTypeCompilationRequest.CreateBatch(
                        paths,
                        descriptors,
                        references.Paths,
                        transformInput.defines,
                        references.ExposesInternals),
                    ct)
                .ConfigureAwait(false);
        }

        private static Dictionary<string, string[]> CollectDeclarationDriftWarnings(TransformWorkerOutputDto output)
        {
            Dictionary<string, string[]> warningsByOwner = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                if (file.preparedDeclarationDriftWarnings.Length > 0)
                {
                    warningsByOwner[file.projectRelativePath] = file.preparedDeclarationDriftWarnings;
                }
            }

            return warningsByOwner;
        }

        // Why this reload's additions as well: the introduced-type compilation runs before the
        // transform run records them, and it cannot see them any more than an earlier reload's.
        private static HotReloadIntroducedTypeAddedMemberNames CollectAddedMemberNames(
            HotReloadDomain domain,
            TransformWorkerOutputDto output)
        {
            HashSet<string> names = HotReloadActiveAddedMemberNames.Collect(
                domain.DescribeAddedMembers(),
                domain.DescribeAddedFields());
            HashSet<string> enumMemberNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                names.UnionWith(file.plannedAddedMemberNames);
                enumMemberNames.UnionWith(file.plannedAddedEnumMemberNames);
            }

            return new HotReloadIntroducedTypeAddedMemberNames(names, enumMemberNames);
        }

        // Why the same sources and references: preparation asks the worker which declarations of
        // this very run are new, so anything that changes what the run compiles against would make
        // it plan a type the transform run then sees differently.
        private static TransformWorkerInputDto BuildPrepareInput(TransformWorkerInputDto transformInput)
        {
            return new TransformWorkerInputDto
            {
                operation = HotReloadConstants.PrepareIntroducedTypesOperation,
                sources = transformInput.sources,
                defines = transformInput.defines,
                referencePaths = transformInput.referencePaths,
                targetTypesAssemblyPath = transformInput.targetTypesAssemblyPath,
                targetAssemblyName = transformInput.targetAssemblyName,
                targetAssemblyMvid = transformInput.targetAssemblyMvid,
                assemblySourcePaths = transformInput.assemblySourcePaths,
                changedSiblingSourcePaths = transformInput.changedSiblingSourcePaths,
                introducedTypeArtifacts = transformInput.introducedTypeArtifacts
            };
        }

        // Why only the owners: the commit boundary compares what the artifact was compiled from
        // against what the transform run read, and only the files that declare an introduced type
        // took part in that compilation.
        private static Dictionary<string, string> CollectOwnerSourceHashes(
            TransformWorkerOutputDto output,
            IReadOnlyList<HotReloadIntroducedTypeDescriptor> descriptors)
        {
            HashSet<string> ownerPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (HotReloadIntroducedTypeDescriptor descriptor in descriptors)
            {
                ownerPaths.Add(descriptor.OwnerProjectRelativePath);
            }

            Dictionary<string, string> hashesByOwnerPath =
                new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                if (!ownerPaths.Contains(file.projectRelativePath))
                {
                    continue;
                }

                hashesByOwnerPath[file.projectRelativePath] = file.sourceContentSha256;
            }

            Debug.Assert(
                hashesByOwnerPath.Count == ownerPaths.Count,
                "Every owner of an introduced type must have a row in the preparation output.");
            return hashesByOwnerPath;
        }

        // Why this one diagnostic fails the run: every other unsupported declaration simply is not
        // introduced, and the source that declares it stays in the tree. A declaration this domain
        // already retains an assembly for is taken out of the tree either way, so continuing would
        // bind callers against the retained definition the edited source no longer declares.
        private static List<HotReloadIntroducedTypeNotice> CollectNotices(TransformWorkerOutputDto output)
        {
            List<HotReloadIntroducedTypeNotice> notices = new List<HotReloadIntroducedTypeNotice>();
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                foreach (TransformWorkerReasonDto diagnostic in file.introducedTypeDiagnostics)
                {
                    if (HotReloadIntroducedTypeFailureCodes.IsRedefinedTypeFailure(diagnostic.code))
                    {
                        continue;
                    }

                    notices.Add(
                        new HotReloadIntroducedTypeNotice(
                            file.projectRelativePath,
                            HotReloadWorkerReasonText.Render(diagnostic),
                            !HotReloadIntroducedTypeFailureCodes.IsRunScoped(diagnostic.code),
                            HotReloadIntroducedTypeFailureCodes.FindRefusedTypeMetadataName(
                                diagnostic.code,
                                diagnostic.args)));
                }
            }

            return notices;
        }

        private static List<HotReloadIntroducedTypeOutcome> CollectRedefinedTypeFailures(
            TransformWorkerOutputDto output,
            string targetAssemblyName)
        {
            List<HotReloadIntroducedTypeOutcome> failures = new List<HotReloadIntroducedTypeOutcome>();
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                foreach (TransformWorkerReasonDto diagnostic in file.introducedTypeDiagnostics)
                {
                    if (!HotReloadIntroducedTypeFailureCodes.IsRedefinedTypeFailure(diagnostic.code))
                    {
                        continue;
                    }

                    failures.Add(
                        HotReloadIntroducedTypeOutcome.Failed(
                            diagnostic.args[0],
                            targetAssemblyName,
                            file.projectRelativePath,
                            HotReloadWorkerReasonText.Render(diagnostic)));
                }
            }

            return failures;
        }

        // Why refused here and not by the artifact batch: two files of one group declaring the
        // same type is an editing mistake the reload has to report against both files, while the
        // batch's uniqueness rule is an internal contract whose violation would throw out of the
        // run and leave the group with no result at all.
        // Why one row per owner: the mistake is in every file that declares the type, and a report
        // that named only one of them would send the reader to a file that is correct on its own.
        // Why every repeated declaration and not the first: a group can declare one type in three
        // files, or double-declare two types, and a report that stopped at the first pair would
        // hide the rest until the reader fixed that pair and reloaded again.
        private static List<HotReloadIntroducedTypeOutcome> CollectDoubleDeclaredTypeFailures(
            IReadOnlyList<HotReloadIntroducedTypeDescriptor> descriptors,
            string targetAssemblyName)
        {
            List<string> identityOrder = new List<string>();
            Dictionary<string, List<HotReloadIntroducedTypeDescriptor>> declarationsByIdentity =
                new Dictionary<string, List<HotReloadIntroducedTypeDescriptor>>(StringComparer.Ordinal);
            foreach (HotReloadIntroducedTypeDescriptor descriptor in descriptors)
            {
                string identity = descriptor.BuildIdentity();
                if (!declarationsByIdentity.TryGetValue(
                        identity,
                        out List<HotReloadIntroducedTypeDescriptor> declarations))
                {
                    declarations = new List<HotReloadIntroducedTypeDescriptor>();
                    declarationsByIdentity[identity] = declarations;
                    identityOrder.Add(identity);
                }

                declarations.Add(descriptor);
            }

            List<HotReloadIntroducedTypeOutcome> failures = new List<HotReloadIntroducedTypeOutcome>();
            foreach (string identity in identityOrder)
            {
                AppendDoubleDeclaredRows(failures, declarationsByIdentity[identity], targetAssemblyName);
            }

            return failures;
        }

        private static void AppendDoubleDeclaredRows(
            List<HotReloadIntroducedTypeOutcome> failures,
            IReadOnlyList<HotReloadIntroducedTypeDescriptor> declarations,
            string targetAssemblyName)
        {
            if (declarations.Count < 2)
            {
                return;
            }

            List<string> ownerPaths = new List<string>(declarations.Count);
            foreach (HotReloadIntroducedTypeDescriptor declaration in declarations)
            {
                ownerPaths.Add(declaration.OwnerProjectRelativePath);
            }

            string reason = "Introduced type " + declarations[0].MetadataName.Value
                + " is declared in more than one file of the group: "
                + string.Join(", ", ownerPaths) + ".";
            foreach (HotReloadIntroducedTypeDescriptor declaration in declarations)
            {
                failures.Add(
                    HotReloadIntroducedTypeOutcome.Failed(
                        declaration.MetadataName.Value,
                        targetAssemblyName,
                        declaration.OwnerProjectRelativePath,
                        reason));
            }
        }

        // Why marked here rather than where the warning is worded: this is the only run that
        // plans introduced types, so it is the only place that can tell a file declaring one from
        // a file whose missing baseline a compile would establish.
        private static void MarkFilesDeclaringIntroducedTypes(
            IReadOnlyList<HotReloadGroupFile> files,
            TransformWorkerOutputDto output)
        {
            StringComparer comparer = HotReloadSourcePathNormalizer.ProjectRelativePathComparer();
            foreach (TransformWorkerFileOutputDto fileOutput in output.files)
            {
                if (fileOutput.introducedTypes.Length == 0 && fileOutput.introducedTypeReuses.Length == 0)
                {
                    continue;
                }

                foreach (HotReloadGroupFile file in files)
                {
                    if (comparer.Equals(file.ProjectRelativePath, fileOutput.projectRelativePath))
                    {
                        file.DeclaresIntroducedType = true;
                    }
                }
            }
        }

        // Why the owner comes from the file row and not the reuse row: the worker records a reuse
        // on the unit whose source declares it, so the row that holds it is the attribution.
        private static List<HotReloadIntroducedTypeOutcome> CollectAlreadyActiveTypes(
            TransformWorkerOutputDto output)
        {
            List<HotReloadIntroducedTypeOutcome> outcomes = new List<HotReloadIntroducedTypeOutcome>();
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                foreach (TransformWorkerIntroducedTypeReuseDto reuse in file.introducedTypeReuses)
                {
                    outcomes.Add(
                        HotReloadIntroducedTypeOutcome.AlreadyActive(
                            reuse.metadataName,
                            reuse.originalAssemblyName,
                            file.projectRelativePath,
                            reuse.bodyEdited));
                }
            }

            return outcomes;
        }

        private static List<HotReloadIntroducedTypeDescriptor> CollectDescriptors(
            TransformWorkerOutputDto output)
        {
            List<HotReloadIntroducedTypeDescriptor> descriptors =
                new List<HotReloadIntroducedTypeDescriptor>();
            foreach (TransformWorkerFileOutputDto file in output.files)
            {
                foreach (TransformWorkerIntroducedTypeDto introducedType in file.introducedTypes)
                {
                    descriptors.Add(
                        new HotReloadIntroducedTypeDescriptor(
                            introducedType.originalAssemblyName,
                            introducedType.originalAssemblyMvid,
                            introducedType.metadataName,
                            introducedType.ownerProjectRelativePath,
                            introducedType.declarationFingerprint,
                            introducedType.source,
                            introducedType.stubbedMethodKeys));
                }
            }

            return descriptors;
        }
    }
}
