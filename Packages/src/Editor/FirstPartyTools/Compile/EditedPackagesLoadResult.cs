using System;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What the package step leaves for the compile: a note and a Warning to carry, or what stops it:
    /// Unity's errors, or a script compilation Unity did not start.
    /// </summary>
    internal sealed class EditedPackagesLoadResult
    {
        private EditedPackagesLoadResult(
            string[] errors,
            CompileStartPendingDiagnostics notStarted,
            string packagesNote,
            string warning)
        {
            NotStarted = notStarted;
            Errors = errors;
            PackagesNote = packagesNote;
            Warning = warning;
        }

        public bool CanCompile => Errors.Length == 0 && NotStarted == null;

        public string[] Errors { get; }

        /// <summary>
        /// The Editor state when Unity did not start compiling the scripts of the loaded packages, or null.
        /// </summary>
        public CompileStartPendingDiagnostics NotStarted { get; }

        /// <summary>
        /// What the compile answer says about edited packages, or null when there is nothing to say.
        /// </summary>
        public string PackagesNote { get; }

        /// <summary>
        /// The Warning the compile answer must carry, including one from a compile this load interrupted.
        /// </summary>
        public string Warning { get; }

        internal static EditedPackagesLoadResult ReadyToCompile(string packagesNote, string warning)
        {
            return new EditedPackagesLoadResult(Array.Empty<string>(), null, packagesNote, warning);
        }

        internal static EditedPackagesLoadResult Failed(string[] errors, string warning)
        {
            Debug.Assert(errors != null && errors.Length > 0, "a failed load must have at least one error");
            return new EditedPackagesLoadResult(errors, null, null, warning);
        }

        internal static EditedPackagesLoadResult CompileNotStarted(
            CompileStartPendingDiagnostics diagnostics,
            string warning)
        {
            Debug.Assert(diagnostics != null, "diagnostics must not be null");
            return new EditedPackagesLoadResult(Array.Empty<string>(), diagnostics, null, warning);
        }
    }
}
