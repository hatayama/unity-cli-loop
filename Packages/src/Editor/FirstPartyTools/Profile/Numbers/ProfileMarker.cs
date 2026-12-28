using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The name of a recorded item, read once: what it is and how a reader of the project calls it.
    /// </summary>
    internal sealed class ProfileMarker
    {
        private const string PlayerLoopName = "PlayerLoop";
        private const string AllocationName = "GC.Alloc";
        private const string ProfilerPrefix = "Profiler.";

        // Holds the overlays that show simulated input. The other assemblies of uloop also run code of the project, such as
        // an Update that a hot reload added.
        private const string UloopRuntimeAssembly = "UnityCLILoop.Runtime";
        private const string UpdateStage = "Update";

        private static readonly HashSet<string> WrapperNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "UpdateScene",
            "BehaviourUpdate",
            "FixedBehaviourUpdate",
            "LateBehaviourUpdate",
            "CoroutinesDelayedCalls"
        };

        private static readonly HashSet<string> FrameStages = new HashSet<string>(StringComparer.Ordinal)
        {
            "TimeUpdate",
            "Initialization",
            "EarlyUpdate",
            "FixedUpdate",
            "PreUpdate",
            UpdateStage,
            "PreLateUpdate",
            "PostLateUpdate"
        };

        // Where Unity versions and graphics backends put the wait for Application.targetFrameRate and for the display.
        private static readonly HashSet<string> WaitNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "WaitForTargetFPS",
            "TimeUpdate.WaitForLastPresentationAndUpdateTime",
            "WaitForLastPresentation",
            "Gfx.WaitForPresent",
            "Gfx.WaitForPresentOnGfxThread",
            "Gfx.PresentFrame"
        };

        private ProfileMarker(ProfileMarkerKind kind, string name, string linesTarget, bool isGameUpdate)
        {
            Kind = kind;
            Name = name;
            LinesTarget = linesTarget;
            IsGameUpdate = isGameUpdate;
        }

        internal ProfileMarkerKind Kind { get; }

        internal string Name { get; }

        /// <summary>The method as <c>--lines</c> takes it, or null when it is not a method of the project.</summary>
        internal string LinesTarget { get; }

        /// <summary>Whether only a frame in which the game advanced has this item.</summary>
        internal bool IsGameUpdate { get; }

        /// <summary>Whether the time below this item is no work of the game.</summary>
        internal bool IsExcluded => Kind == ProfileMarkerKind.Wait || Kind == ProfileMarkerKind.ToolOverhead;

        internal static ProfileMarker Read(string recordedName, IProfiledCode code)
        {
            if (string.IsNullOrEmpty(recordedName))
            {
                throw new ArgumentException("A recorded item has a name.", nameof(recordedName));
            }

            if (code == null)
            {
                throw new ArgumentNullException(nameof(code));
            }

            if (ScriptMethodName.IsMethodMarker(recordedName))
            {
                ScriptMethodName method = ScriptMethodName.FromMarker(recordedName, code);
                ProfileMarkerKind kind = method.AssemblyName == UloopRuntimeAssembly
                    ? ProfileMarkerKind.ToolOverhead
                    : ProfileMarkerKind.Method;
                string target = code.IsProjectAssembly(method.AssemblyName) ? method.Target : null;
                return new ProfileMarker(kind, method.Display, target, false);
            }

            string stage = FrameStage(recordedName);
            return new ProfileMarker(KindOf(recordedName, stage), recordedName, null, stage == UpdateStage);
        }

        private static ProfileMarkerKind KindOf(string name, string stage)
        {
            if (name == PlayerLoopName)
            {
                return ProfileMarkerKind.PlayerLoop;
            }

            if (name == AllocationName)
            {
                return ProfileMarkerKind.Allocation;
            }

            if (WaitNames.Contains(name))
            {
                return ProfileMarkerKind.Wait;
            }

            if (name.StartsWith(ProfilerPrefix, StringComparison.Ordinal))
            {
                return ProfileMarkerKind.ToolOverhead;
            }

            return stage != null || WrapperNames.Contains(name) ? ProfileMarkerKind.Wrapper : ProfileMarkerKind.Engine;
        }

        private static string FrameStage(string name)
        {
            int end = name.IndexOf('.');
            string stage = end > 0 ? name.Substring(0, end) : string.Empty;
            return FrameStages.Contains(stage) ? stage : null;
        }
    }
}
