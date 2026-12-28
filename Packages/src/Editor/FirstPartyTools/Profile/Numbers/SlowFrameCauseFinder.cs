using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Names what a slow frame spent its time on: the hot path from the start of the frame, following the child that
    /// takes most of the time as long as that is a large part of the frame.
    /// </summary>
    internal static class SlowFrameCauseFinder
    {
        // Below this share a child is one of several things that made the frame slow, not the reason for it.
        private const double HotShare = 0.4;

        // A path through the engine can be ten names long. The first name says where it starts and the last one what it is.
        private const int MostNamesInCause = 3;

        private const string PathSeparator = " > ";

        internal static (string cause, string linesTarget) Find(ProfileFrameTree frame)
        {
            if (frame == null)
            {
                throw new ArgumentNullException(nameof(frame));
            }

            List<ProfileMarker> path = new List<ProfileMarker>();
            HotItem item = new HotItem(null, frame.PlayerLoops, frame.GameMs);
            while (true)
            {
                HotItem child = FindLargestChild(frame, item.Indexes);
                if (child == null || child.TotalMs < frame.GameMs * HotShare)
                {
                    break;
                }

                if (HasTellingName(child.Marker) && !IsPartOfEngineCall(path, child.Marker))
                {
                    path.Add(child.Marker);
                }

                item = child;
            }

            return path.Count > 0
                ? (Join(path), path.LastOrDefault(marker => marker.LinesTarget != null)?.LinesTarget)
                : NameWithoutHotPath(frame, item);
        }

        // Many scripts can share the time so that none of them is hot. The stage of the frame they run in says nothing to
        // a reader, so the largest of them is named, with the word that keeps it from reading as the whole reason.
        private static (string cause, string linesTarget) NameWithoutHotPath(ProfileFrameTree frame, HotItem stage)
        {
            double selfMs = stage.Indexes.Sum(frame.SelfMs);
            HotItem child = FindLargestChild(frame, stage.Indexes);
            while (child != null && child.TotalMs > selfMs)
            {
                if (HasTellingName(child.Marker))
                {
                    return ($"Several, most time in {child.Marker.Name}", child.Marker.LinesTarget);
                }

                child = FindLargestChild(frame, child.Indexes);
            }

            return (frame.Marker(stage.Indexes[0]).Name, null);
        }

        // What a script called is a line its author can change; how the engine divides that call is not, and the largest
        // part of it differs from frame to frame.
        private static bool IsPartOfEngineCall(List<ProfileMarker> path, ProfileMarker marker)
        {
            return marker.Kind == ProfileMarkerKind.Engine
                && path.Count >= 2
                && path[path.Count - 1].Kind == ProfileMarkerKind.Engine
                && path[path.Count - 2].LinesTarget != null;
        }

        private static bool HasTellingName(ProfileMarker marker)
        {
            return marker.Kind == ProfileMarkerKind.Method || marker.Kind == ProfileMarkerKind.Engine;
        }

        private static string Join(List<ProfileMarker> path)
        {
            string[] names = path.Select(marker => marker.Name).ToArray();
            return names.Length > MostNamesInCause
                ? string.Join(PathSeparator, names[0], "...", names[names.Length - 1])
                : string.Join(PathSeparator, names);
        }

        // Items of the same name count together: a hundred enemies that take little each are one cause.
        private static HotItem FindLargestChild(ProfileFrameTree frame, List<int> parents)
        {
            Dictionary<string, HotItem> children = new Dictionary<string, HotItem>(StringComparer.Ordinal);
            foreach (int parent in parents)
            {
                for (int child = parent + 1; child < frame.SubtreeEnd(parent); child = frame.SubtreeEnd(child))
                {
                    ProfileMarker marker = frame.Marker(child);
                    if (!children.TryGetValue(marker.Name, out HotItem item))
                    {
                        item = new HotItem(marker, new List<int>(), 0.0);
                        children.Add(marker.Name, item);
                    }

                    item.Indexes.Add(child);
                    item.TotalMs += frame.TotalMs(child);
                }
            }

            return children.Values.OrderByDescending(item => item.TotalMs).FirstOrDefault();
        }

        private sealed class HotItem
        {
            internal HotItem(ProfileMarker marker, List<int> indexes, double totalMs)
            {
                Marker = marker;
                Indexes = indexes;
                TotalMs = totalMs;
            }

            internal ProfileMarker Marker { get; }

            internal List<int> Indexes { get; }

            internal double TotalMs { get; set; }
        }
    }
}
