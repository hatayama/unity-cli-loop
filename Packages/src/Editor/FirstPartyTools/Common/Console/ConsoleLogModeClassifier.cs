using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Classifies Unity Console entry mode flags without depending on Editor state.
    /// </summary>
    internal sealed class ConsoleLogModeClassifier
    {
        // Values of Unity's internal LogMessageFlags and ConsoleWindow.Mode. The script flags alone are not enough:
        // messages that the engine, the importers, or the compiler write carry their own severity flags.
        private const int NativeErrorFlag = 1 << 0;
        private const int NativeAssertFlag = 1 << 1;
        private const int FatalFlag = 1 << 4;
        private const int AssetImportErrorFlag = 1 << 6;
        private const int AssetImportWarningFlag = 1 << 7;
        private const int ScriptingErrorFlag = 1 << 8;
        private const int ScriptingWarningFlag = 1 << 9;
        private const int ScriptCompileErrorFlag = 1 << 11;
        private const int ScriptCompileWarningFlag = 1 << 12;
        private const int ScriptingExceptionFlag = 1 << 17;
        private const int GraphCompileErrorFlag = 1 << 20;
        private const int ScriptingAssertionFlag = 1 << 21;

        private const int AssertFlags = NativeAssertFlag | ScriptingAssertionFlag;

        private const int ErrorFlags =
            NativeErrorFlag | FatalFlag | AssetImportErrorFlag | ScriptingErrorFlag |
            ScriptCompileErrorFlag | ScriptingExceptionFlag | GraphCompileErrorFlag;

        private const int WarningFlags = AssetImportWarningFlag | ScriptingWarningFlag | ScriptCompileWarningFlag;

        /// <summary>
        /// Converts Unity's internal log mode to a LogType enum, with the severity the Console window shows.
        /// </summary>
        internal LogType Classify(int mode)
        {
            if ((mode & AssertFlags) != 0)
            {
                return LogType.Assert;
            }

            // An entry can carry flags of several severities, and the Console window shows the most severe one.
            if ((mode & ErrorFlags) != 0)
            {
                return LogType.Error;
            }

            if ((mode & WarningFlags) != 0)
            {
                return LogType.Warning;
            }

            return LogType.Log;
        }

        /// <summary>
        /// Whether the entry is a C# compile error, which the Console keeps until the next successful compile.
        /// </summary>
        internal bool IsScriptCompileError(int mode)
        {
            return (mode & ScriptCompileErrorFlag) != 0;
        }
    }
}
