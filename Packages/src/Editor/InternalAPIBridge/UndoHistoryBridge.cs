using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Looks into Unity's Undo history. The public API changes the history, but does not tell what is in it: it gives no
    /// notice when the history is cleared, and an Undo that finds nothing ends like one that worked.
    /// </summary>
    public static class UndoHistoryBridge
    {
        /// <summary>
        /// Counts the records with a given name that an Undo back to a group would take back.
        /// </summary>
        /// <param name="recordName">The name the records were made with.</param>
        /// <param name="undoGroup">The oldest group to look at.</param>
        public static int CountRecords(string recordName, int undoGroup)
        {
            List<string> records = new();
            Undo.GetRecords(records, out int cursor);
            // The records from the cursor on have been undone already.
            return Enumerable.Range(0, cursor)
                .Count(index => records[index].Contains(recordName) && Undo.GetGroupFromStack(index) >= undoGroup);
        }
    }
}
