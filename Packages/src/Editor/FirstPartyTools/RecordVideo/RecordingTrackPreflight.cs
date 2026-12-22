using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The start-time checks for --track, kept out of the use case: refuses --track on actions that would
    /// ignore it, turns the specs into bindings before any file exists, and builds the per-recording pipeline
    /// once the frame size is known.
    /// </summary>
    internal static class RecordingTrackPreflight
    {
        /// <summary>
        /// Null when the action may run. Checked before stop, status and mark are dispatched, so a mistyped
        /// command never stops or marks a recording on its way to being rejected.
        /// </summary>
        internal static string FindActionProblem(RecordVideoAction action, IReadOnlyList<string> tracks)
        {
            if (action == RecordVideoAction.start || tracks == null || tracks.Count == 0)
            {
                return null;
            }

            return $"--track is used only when a recording starts; it cannot be combined with --action {action}.";
        }

        /// <summary>
        /// Null plan and null error when there are no tracks.
        /// </summary>
        internal static RecordingTrackPlan Prepare(IReadOnlyList<string> tracks, out string error)
        {
            error = null;
            RecordingTrackSpecListResult parsed = RecordingTrackSpecParser.ParseAll(tracks);
            if (parsed.Error != null)
            {
                error = parsed.Error;
                return null;
            }

            if (parsed.Specs.Count == 0)
            {
                return null;
            }

            RecordingTrackTypeCatalog catalog = RecordingTrackTypeCatalog.FromEditor();
            List<RecordingTrackBinding> bindings = new List<RecordingTrackBinding>(parsed.Specs.Count);
            foreach (RecordingTrackSpec spec in parsed.Specs)
            {
                RecordingTrackBindingResult bound = RecordingTrackMemberResolver.Resolve(spec, catalog);
                if (bound.Error != null)
                {
                    error = $"--track '{spec.Text}': {bound.Error}";
                    return null;
                }

                bindings.Add(bound.Binding);
            }

            return new RecordingTrackPlan(bindings);
        }
    }

    /// <summary>
    /// Bindings that passed the metadata checks, waiting for the frame size to become a pipeline.
    /// </summary>
    internal sealed class RecordingTrackPlan
    {
        private readonly IReadOnlyList<RecordingTrackBinding> _bindings;
        private readonly string[] _labels;

        internal RecordingTrackPlan(IReadOnlyList<RecordingTrackBinding> bindings)
        {
            _bindings = bindings;
            List<RecordingTrackSpec> specs = new List<RecordingTrackSpec>(bindings.Count);
            foreach (RecordingTrackBinding binding in bindings)
            {
                specs.Add(binding.Spec);
            }

            _labels = RecordingTrackLabels.Build(specs);
        }

        /// <summary>
        /// Builds the pipeline for a game frame of this size, or explains why it cannot: too narrow for the band,
        /// too tall with it, or a path or component that is already ambiguous in the loaded scenes.
        /// </summary>
        internal RecordingTrackPipeline CreatePipeline(int width, int height, int maxTextureSize, out string error)
        {
            TrackBandLayoutResult layout = TrackBandLayout.Create(width, _labels);
            if (layout.Error != null)
            {
                error = layout.Error;
                return null;
            }

            if (height + layout.Layout.Height > maxTextureSize)
            {
                error = $"the recording is {height} px tall; with the --track band it would exceed this GPU's "
                    + $"{maxTextureSize} px texture limit. Lower --resolution-scale.";
                return null;
            }

            RecordingTrackSampler sampler = new RecordingTrackSampler(_bindings, new RecordingTrackObjectLocator(), null);
            error = sampler.FindStartProblem();
            if (error != null)
            {
                return null;
            }

            List<RecordingTrackSpec> specs = new List<RecordingTrackSpec>(_bindings.Count);
            List<RecordingTrackValueKind> kinds = new List<RecordingTrackValueKind>(_bindings.Count);
            foreach (RecordingTrackBinding binding in _bindings)
            {
                specs.Add(binding.Spec);
                kinds.Add(binding.ValueKind);
            }

            RecordingTrackSeries series = new RecordingTrackSeries(specs, kinds, _labels);
            return new RecordingTrackPipeline(sampler, series, layout.Layout, width, height);
        }

        internal static int CurrentMaxTextureSize => SystemInfo.maxTextureSize;
    }
}
