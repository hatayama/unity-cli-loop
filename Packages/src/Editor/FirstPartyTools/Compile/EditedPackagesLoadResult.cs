using System;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What the package step leaves for the compile: a note and a Warning to carry, or the errors that stop it.
    /// </summary>
    internal sealed class EditedPackagesLoadResult
    {
        private EditedPackagesLoadResult(string[] errors, string packagesNote, string warning)
        {
            Errors = errors;
            PackagesNote = packagesNote;
            Warning = warning;
        }

        public bool CanCompile => Errors.Length == 0;

        public string[] Errors { get; }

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
            return new EditedPackagesLoadResult(Array.Empty<string>(), packagesNote, warning);
        }

        internal static EditedPackagesLoadResult Failed(string[] errors, string warning)
        {
            Debug.Assert(errors != null && errors.Length > 0, "a failed load must have at least one error");
            return new EditedPackagesLoadResult(errors, null, warning);
        }
    }
}
