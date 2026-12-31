using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One method that calls another, as the two are loaded in this domain.
    /// </summary>
    public sealed class HotReloadLoadedCall
    {
        /// <summary>The method that is called: one of the methods the search was asked about.</summary>
        public MethodBase Target { get; }

        /// <summary>
        /// The method whose own body holds the call, which is the compiler-generated one for a call
        /// inside a lambda, an iterator or an async method. Null when the caller's assembly was
        /// compiled again after it was loaded, so that the loaded method cannot be told.
        /// </summary>
        public MethodBase Caller { get; }

        /// <summary>The caller as a message names it: the user's method for an iterator or an async method.</summary>
        public string CallerLabel { get; }

        internal HotReloadLoadedCall(MethodBase target, MethodBase caller, string callerLabel)
        {
            Target = target;
            Caller = caller;
            CallerLabel = callerLabel;
        }
    }
}
