using System.Reflection;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// An added method that Unity would call, and the shim that runs it.
    /// </summary>
    internal readonly struct HotReloadUnityMessageShim
    {
        internal HotReloadUnityMessageShim(string messageName, MethodInfo method)
        {
            Debug.Assert(!string.IsNullOrEmpty(messageName), "messageName must not be empty.");
            Debug.Assert(method != null, "method must not be null.");
            MessageName = messageName;
            Method = method;
        }

        /// <summary>
        /// The name that Unity dispatches on, which the shim does not tell: the worker numbers most
        /// shims, and names the shim of an accessor after its property when the accessor asks for it.
        /// </summary>
        internal string MessageName { get; }

        internal MethodInfo Method { get; }
    }
}
