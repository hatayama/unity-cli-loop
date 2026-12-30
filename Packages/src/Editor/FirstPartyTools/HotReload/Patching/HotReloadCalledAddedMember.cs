using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One added member a reloaded body calls, as the reload that applied the body resolved it:
    /// the label the added-member ledger keys it by, the project-relative path of the file that
    /// declared it then, and the content that file had.
    /// </summary>
    /// <remarks>
    /// Why the declaring file is kept: once a later reload retires the member, the ledger no longer
    /// knows where it came from, and a run that touches that file is one that has to say the call
    /// was left behind.
    /// Why its content: a later reload can register the member again under the same label, and the
    /// body goes on calling the member as it was.
    /// </remarks>
    internal sealed class HotReloadCalledAddedMember
    {
        internal HotReloadCalledAddedMember(string label, string declaringFilePath, string declaringContentSha256)
        {
            if (string.IsNullOrEmpty(label))
            {
                throw new ArgumentException("A called added member is recorded with its ledger label.", nameof(label));
            }

            if (string.IsNullOrEmpty(declaringFilePath))
            {
                throw new ArgumentException(
                    "A called added member is recorded with the project-relative path of its declaring file.",
                    nameof(declaringFilePath));
            }

            if (string.IsNullOrEmpty(declaringContentSha256))
            {
                throw new ArgumentException(
                    "A called added member is recorded with the hash of its declaring file's content.",
                    nameof(declaringContentSha256));
            }

            Label = label;
            DeclaringFilePath = declaringFilePath;
            DeclaringContentSha256 = declaringContentSha256;
        }

        internal string Label { get; }

        internal string DeclaringFilePath { get; }

        internal string DeclaringContentSha256 { get; }
    }
}
