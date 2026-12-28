using System;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.Tests.SerializedFieldFixtures
{
    /// <summary>
    /// Component that tests save in a prefab. Unity allows that only for a component in a file of its own name and
    /// outside of an Editor assembly.
    /// </summary>
    public sealed class ManagedReferenceFixture : MonoBehaviour
    {
        public interface IEffect
        {
        }

        [Serializable]
        public sealed class Kept : IEffect
        {
            public int amount = 1;
        }

        [Serializable]
        public sealed class Renamed : IEffect
        {
            public int amount = 2;
        }

        [SerializeReference] public IEffect kept;
        [SerializeReference] public IEffect renamed;
    }
}
