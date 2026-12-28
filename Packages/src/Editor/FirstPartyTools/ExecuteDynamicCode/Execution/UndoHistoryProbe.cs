using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Shows whether Unity's Undo history still holds what was recorded in it. The history gives no notice when
    /// it is cleared, for example because a scene was closed, and an Undo that does nothing looks like one that worked.
    /// </summary>
    internal sealed class UndoHistoryProbe : ScriptableObject
    {
        [SerializeField] private bool _changedAfterRecording;

        /// <summary>
        /// True from Arm until an Undo takes the probe back.
        /// </summary>
        internal bool IsArmed => _changedAfterRecording;

        internal static UndoHistoryProbe Create()
        {
            UndoHistoryProbe probe = CreateInstance<UndoHistoryProbe>();
            // Opening another scene unloads loose objects, and the probe has to outlive that.
            probe.hideFlags = HideFlags.HideAndDontSave;
            return probe;
        }

        /// <summary>
        /// Records the probe in the current Undo group and changes it afterwards, so only Undo can change it back.
        /// </summary>
        internal void Arm(string stepName)
        {
            _changedAfterRecording = false;
            Undo.RegisterCompleteObjectUndo(this, stepName);
            _changedAfterRecording = true;
        }

        /// <summary>
        /// Removes the probe and its records, which would otherwise bring the probe back with a later Undo.
        /// </summary>
        internal void Discard()
        {
            Undo.ClearUndo(this);
            DestroyImmediate(this);
        }
    }
}
