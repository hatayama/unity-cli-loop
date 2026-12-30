using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the sibling records of a live domain.
    /// </summary>
    internal sealed class HotReloadDomainCarriedInLookup : IHotReloadCarriedInLookup
    {
        private readonly HotReloadDomain _domain;

        internal HotReloadDomainCarriedInLookup(HotReloadDomain domain)
        {
            _domain = domain ?? throw new ArgumentNullException(nameof(domain));
        }

        public string TryGetCompanionHash(string projectRelativePath)
        {
            return _domain.CompanionSources.TryGetHash(projectRelativePath);
        }

        public string TryGetAppliedHash(string projectRelativePath)
        {
            return _domain.AppliedSources.TryGetAppliedSource(projectRelativePath)?.Hash;
        }

        public bool IsActive(string projectRelativePath)
        {
            return ListActivePaths().Contains(projectRelativePath);
        }

        /// <summary>
        /// The files that hold changes of their own: patched methods, added members, or the
        /// declarations of introduced types. The sibling planner brings back the same set.
        /// </summary>
        internal HashSet<string> ListActivePaths()
        {
            HashSet<string> activePaths = ListPathsWithChangedMembers();
            // Why the declaring files of introduced types count as active: removing the last
            // introduced type from such a file leaves no row, yet the file had changes of its own,
            // and a Play-entry reload drops the types while the companion ledger comes back.
            activePaths.UnionWith(ListPathsOfIntroducedTypes());
            return activePaths;
        }

        /// <summary>
        /// The files that hold patched methods or added members, which a reload takes off when the file
        /// does not hold them any more.
        /// </summary>
        internal HashSet<string> ListPathsWithChangedMembers()
        {
            HashSet<string> paths = new HashSet<string>(
                _domain.ListActiveFilePaths(),
                HotReloadSourcePathNormalizer.ProjectRelativePathComparer());
            paths.UnionWith(_domain.ListPathsWithActiveAddedMembers());
            return paths;
        }

        /// <summary>
        /// The files that declared the introduced types, which stay when a file does not declare them any
        /// more.
        /// </summary>
        internal IReadOnlyList<string> ListPathsOfIntroducedTypes()
        {
            return _domain.IntroducedTypes.DescribeActive()
                .Select(type => type.OwnerProjectRelativePath)
                .Where(path => !string.IsNullOrEmpty(path))
                .ToArray();
        }
    }
}
