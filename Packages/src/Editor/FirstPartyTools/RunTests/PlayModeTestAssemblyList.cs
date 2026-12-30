using System;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The list of assemblies with PlayMode tests that the Test Framework loads for a run and keeps for the whole domain.
    /// run-tests starts PlayMode runs without a domain reload, so the list of one run is still there in the next one.
    /// </summary>
    internal static class PlayModeTestAssemblyList
    {
        public const string ProviderTypeName = "UnityEngine.TestTools.Utils.PlayerTestAssemblyProvider";
        public const string ListFieldName = "m_LoadedAssemblies";

        /// <summary>
        /// Makes the next PlayMode run load the list again, as in a new domain. Call it on the Unity main thread before Play
        /// Mode starts. Nothing happens when the type is missing or keeps no such list, which other versions of the Test
        /// Framework may do.
        /// </summary>
        public static void Forget(Type provider)
        {
            // Why needed: Test Framework 1.8, the one of Unity 6000.6, empties a list that is there whenever Play Mode starts
            // and then takes the empty one for a loaded one, so every run after the first one would find no PlayMode test.
            provider?.GetField(ListFieldName, BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
        }
    }
}
