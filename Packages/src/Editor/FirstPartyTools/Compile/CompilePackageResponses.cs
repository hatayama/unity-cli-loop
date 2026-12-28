using System;
using System.Linq;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Words what a compile answer says about edited packages.
    /// </summary>
    internal static class CompilePackageResponses
    {
        internal const string NotLoadedWithoutWaitNote =
            "The files in Packages/ changed and Unity has not loaded the packages they ask for, so this result is for the packages loaded before. " +
            "Run 'uloop compile' without --no-wait-for-domain-reload to load them.";

        private const string LoadFailedMessage =
            "The project was not compiled, because Unity could not load the packages Packages/manifest.json asks for. See Errors.";
        private const string LoadFailedNextAction =
            "Correct the package that Errors names, in Packages/manifest.json or its folder in Packages/, then run 'uloop compile' again. " +
            "It loads the packages again even when no file changed, for example after a network failure.";

        /// <summary>
        /// Creates the answer of a compile that stopped because the packages are not loaded.
        /// </summary>
        internal static CompileResponse CreateNotLoaded(EditedPackagesLoadResult load)
        {
            Debug.Assert(load != null && !load.CanCompile, "load must be a failed load");

            return load.NotStarted == null
                ? CreateLoadFailed(load)
                : CompileResponseFactory.CreateResponse(
                    CompileResultFactory.CreateNotStartedResult(load.NotStarted),
                    load.Warning);
        }

        private static CompileResponse CreateLoadFailed(EditedPackagesLoadResult load)
        {
            return new CompileResponse(
                success: false,
                errorCount: load.Errors.Length,
                warningCount: 0,
                errors: load.Errors.Select(error => new CompileIssue(error, "", 0)).ToArray(),
                warnings: Array.Empty<CompileIssue>(),
                message: LoadFailedMessage)
            {
                ErrorCode = CompileLifecycleErrorCodes.CompilePackagesNotLoadedErrorCodeText,
                NextActions = new[] { LoadFailedNextAction },
                Warning = load.Warning
            };
        }

        /// <summary>
        /// Adds a note about packages as the last part of the answer's Message. A null note adds nothing.
        /// </summary>
        internal static void AppendNote(CompileResponse response, string packagesNote)
        {
            Debug.Assert(response != null, "response must not be null");

            if (packagesNote == null)
            {
                return;
            }

            response.Message = string.IsNullOrEmpty(response.Message)
                ? packagesNote
                : $"{response.Message} {packagesNote}";
        }
    }
}
