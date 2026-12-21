using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Everything --track adds to one recording: reads the values on each captured frame, keeps their summary,
    /// and puts the game frame above a band showing them into the texture the encoder receives. The game frame
    /// itself is never modified, so the change analysis and the sheets see exactly what they saw before.
    /// </summary>
    internal sealed class RecordingTrackPipeline : IDisposable
    {
        private readonly RecordingTrackSampler _sampler;
        private readonly RecordingTrackSeries _series;
        private readonly TrackBandLayout _layout;
        private readonly int _captureWidth;
        private readonly int _captureHeight;
        private readonly Color32[] _band;
        private readonly string[] _cells;
        private Texture2D _composed;

        internal RecordingTrackPipeline(
            RecordingTrackSampler sampler,
            RecordingTrackSeries series,
            TrackBandLayout layout,
            int captureWidth,
            int captureHeight)
        {
            if (sampler.Count != series.Count || sampler.Count != layout.TrackCount)
            {
                throw new ArgumentException("sampler, series and band must describe the same tracks.");
            }

            if (layout.Width != captureWidth)
            {
                throw new ArgumentException("the band must be as wide as the captured frame.", nameof(layout));
            }

            _sampler = sampler;
            _series = series;
            _layout = layout;
            _captureWidth = captureWidth;
            _captureHeight = captureHeight;
            _band = new Color32[captureWidth * layout.Height];
            _cells = new string[sampler.Count];
        }

        /// <summary>Pixels the band adds below the game frame in the encoded video.</summary>
        internal int BandHeight => _layout.Height;

        internal RecordingTrackSlot[] Sample(double seconds)
        {
            RecordingTrackSlot[] slots = _sampler.Sample();
            _series.Add(slots, seconds);
            return slots;
        }

        /// <summary>
        /// Returns the texture to encode: the game frame with the band below it. Unity's raw rows run bottom-up,
        /// so the band is the first rows of the array and the game frame follows it.
        /// </summary>
        internal Texture2D Compose(Texture2D frame, IReadOnlyList<RecordingTrackSlot> slots, int capturedIndex, double seconds)
        {
            if (frame.width != _captureWidth || frame.height != _captureHeight)
            {
                throw new ArgumentException("the frame must have the captured size.", nameof(frame));
            }

            EnsureComposedTexture();
            for (int i = 0; i < _cells.Length; i++)
            {
                _cells[i] = _layout.FormatCell(i, TrackBandText.FormatValue(slots[i]));
            }

            TrackBandRenderer.Render(_layout, _band, TrackBandText.FormatHeader(seconds, capturedIndex), _cells);
            NativeArray<Color32> target = _composed.GetRawTextureData<Color32>();
            NativeArray<Color32>.Copy(_band, 0, target, 0, _band.Length);
            NativeArray<Color32>.Copy(
                frame.GetRawTextureData<Color32>(),
                0,
                target,
                _band.Length,
                _captureWidth * _captureHeight);
            // The encoder reads the texture, so the CPU copy is uploaded the same way the frame sources do it.
            _composed.Apply(false, false);
            return _composed;
        }

        internal List<RecordingTrackSummary> Summarize()
        {
            return _series.Summarize();
        }

        public void Dispose()
        {
            if (_composed == null)
            {
                return;
            }

            UnityEngine.Object.DestroyImmediate(_composed);
            _composed = null;
        }

        private void EnsureComposedTexture()
        {
            if (_composed != null)
            {
                return;
            }

            _composed = new Texture2D(_captureWidth, _captureHeight + _layout.Height, TextureFormat.RGBA32, false);
            // Same reason as the session's frame texture: a window recording can outlive Play Mode.
            _composed.hideFlags = HideFlags.HideAndDontSave;
        }
    }
}
