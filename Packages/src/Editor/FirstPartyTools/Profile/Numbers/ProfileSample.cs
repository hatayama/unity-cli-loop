namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One recorded item of the main thread. A frame is the list of its items in the order they started, so the children
    /// of an item follow it directly.
    /// </summary>
    internal readonly struct ProfileSample
    {
        internal ProfileSample(
            ProfileMarker marker, double milliseconds, int childCount, long allocatedBytes, ulong allocationSite)
        {
            Marker = marker;
            Milliseconds = milliseconds;
            ChildCount = childCount;
            AllocatedBytes = allocatedBytes;
            AllocationSite = allocationSite;
        }

        internal ProfileMarker Marker { get; }

        /// <summary>The time of the item with everything below it.</summary>
        internal double Milliseconds { get; }

        /// <summary>The number of direct children.</summary>
        internal int ChildCount { get; }

        /// <summary>The size of the allocation, zero for every other item.</summary>
        internal long AllocatedBytes { get; }

        /// <summary>A number for the place in the project that allocated, or zero when it was not recorded.</summary>
        internal ulong AllocationSite { get; }
    }
}
