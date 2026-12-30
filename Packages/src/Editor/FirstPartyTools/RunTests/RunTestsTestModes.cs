namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a run-tests request needs to know about the modes that tests can have.
    /// </summary>
    internal static class RunTestsTestModes
    {
        /// <summary>
        /// Says why one request cannot cover the mode; null when it can.
        /// </summary>
        internal static string FindRequestError(UnityCliLoopTestMode testMode)
        {
            switch (testMode)
            {
                case UnityCliLoopTestMode.EditMode:
                case UnityCliLoopTestMode.PlayMode:
                    return null;
                case UnityCliLoopTestMode.All:
                    return "Unsupported test mode: All. Unity runs the tests of one mode per request; send one request for EditMode and one for PlayMode.";
                default:
                    return "Unsupported test mode: " + testMode;
            }
        }

        internal static UnityCliLoopTestMode GetOther(UnityCliLoopTestMode testMode)
        {
            return testMode == UnityCliLoopTestMode.EditMode
                ? UnityCliLoopTestMode.PlayMode
                : UnityCliLoopTestMode.EditMode;
        }
    }
}
