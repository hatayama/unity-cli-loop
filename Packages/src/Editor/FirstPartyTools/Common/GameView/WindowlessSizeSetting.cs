using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Remembers the windowless Play Mode view size that was set, for the rest of the Editor session.
    /// </summary>
    // Why SessionState: the size must survive the domain reloads of a compile and of entering Play Mode, and a
    // restarted Editor must start at Unity's own size, as a fresh one does.
    internal static class WindowlessSizeSetting
    {
        private const string SizeKey = "io.github.hatayama.uloopmcp.windowlessPlayModeViewSize";

        /// <summary>
        /// The remembered size, or null when none is.
        /// </summary>
        internal static Vector2Int? Read()
        {
            int[] edges = SessionState.GetIntArray(SizeKey, null);
            if (edges == null)
            {
                return null;
            }

            return new Vector2Int(edges[0], edges[1]);
        }

        internal static void Save(Vector2Int size)
        {
            SessionState.SetIntArray(SizeKey, new int[] { size.x, size.y });
        }

        internal static void Clear()
        {
            SessionState.EraseIntArray(SizeKey);
        }
    }
}
