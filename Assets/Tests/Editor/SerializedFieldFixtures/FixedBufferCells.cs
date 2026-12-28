using System;

namespace io.github.hatayama.UnityCliLoop.Tests.SerializedFieldFixtures
{
    /// <summary>
    /// A serializable fixed buffer. This assembly allows the unsafe code it needs.
    /// </summary>
    [Serializable]
    public unsafe struct FixedBufferCells
    {
        public fixed int cells[3];
    }
}
