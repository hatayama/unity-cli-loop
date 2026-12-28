using System;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How one attempt to make Unity load the packages ended: loaded, refused with Unity's reasons, or cut short
    /// because Unity did not start the script compilation the load needs.
    /// </summary>
    internal sealed class PackageLoadOutcome
    {
        private PackageLoadOutcome(string[] errors, CompileStartPendingDiagnostics compileNotStarted)
        {
            Errors = errors;
            CompileNotStarted = compileNotStarted;
        }

        /// <summary>
        /// Unity's reason for every package it could not load.
        /// </summary>
        public string[] Errors { get; }

        /// <summary>
        /// The Editor state when the wait for the script compilation was given up, or null when it was not.
        /// </summary>
        public CompileStartPendingDiagnostics CompileNotStarted { get; }

        public bool HasErrors => Errors.Length > 0;

        /// <summary>
        /// Creates the outcome of a load Unity finished. No errors means that every package is loaded.
        /// </summary>
        internal static PackageLoadOutcome Finished(string[] errors)
        {
            Debug.Assert(errors != null, "errors must not be null");
            return new PackageLoadOutcome(errors, null);
        }

        internal static PackageLoadOutcome WithoutCompileStart(CompileStartPendingDiagnostics diagnostics)
        {
            Debug.Assert(diagnostics != null, "diagnostics must not be null");
            return new PackageLoadOutcome(Array.Empty<string>(), diagnostics);
        }
    }
}
