using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Wraps UnityEditor.Media.MediaEncoder as IVideoFrameEncoder, with an optional stereo audio track.
    /// </summary>
    internal sealed class MediaEncoderVideoFrameEncoder : IVideoFrameEncoder, IAudioSampleSink
    {
        private const ushort AudioTrackIndex = 0;
        private const ushort AudioChannels = 2;

        private MediaEncoder _encoder;
        private readonly bool _hasAudio;
        private readonly int _width;
        private readonly int _height;
        private bool _disposed;

        internal MediaEncoderVideoFrameEncoder(
            string filePath,
            int width,
            int height,
            int frameRate,
            bool useVp8,
            RecordVideoQuality quality,
            int audioSampleRate)
        {
            Debug.Assert(!string.IsNullOrEmpty(filePath), "filePath must not be empty.");
            Debug.Assert(audioSampleRate >= 0, "audioSampleRate must be zero (no audio track) or positive.");
            Debug.Assert(width > 0, "width must be positive.");
            Debug.Assert(height > 0, "height must be positive.");
            Debug.Assert(frameRate > 0, "frameRate must be positive.");

            _width = width;
            _height = height;
            _hasAudio = audioSampleRate > 0;
            VideoTrackEncoderAttributes video = CreateAttributes(width, height, frameRate, useVp8, quality);
            _encoder = _hasAudio
                ? new MediaEncoder(filePath, video, CreateAudioAttributes(audioSampleRate))
                : new MediaEncoder(filePath, video);
        }

        public int Width => _width;

        public int Height => _height;

        public bool AddFrame(Texture2D texture)
        {
            Debug.Assert(!_disposed, "AddFrame must not run after Dispose.");
            return _encoder.AddFrame(texture);
        }

        public bool AddSamples(float[] interleaved, int frameCount)
        {
            Debug.Assert(_hasAudio, "AddSamples needs an encoder made with an audio track.");
            Debug.Assert(!_disposed, "AddSamples must not run after Dispose.");
            int sampleCount = frameCount * AudioChannels;
            using (NativeArray<float> samples = new NativeArray<float>(sampleCount, Allocator.Temp))
            {
                NativeArray<float>.Copy(interleaved, samples, sampleCount);
                return _encoder.AddSamples(AudioTrackIndex, samples);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _encoder.Dispose();
            _encoder = null;
        }

        private static AudioTrackAttributes CreateAudioAttributes(int sampleRate)
        {
            return new AudioTrackAttributes
            {
                sampleRate = new MediaRational(sampleRate),
                channelCount = AudioChannels,
                language = ""
            };
        }

        private static VideoTrackEncoderAttributes CreateAttributes(
            int width,
            int height,
            int frameRate,
            bool useVp8,
            RecordVideoQuality quality)
        {
            VideoTrackEncoderAttributes attributes = useVp8
                ? new VideoTrackEncoderAttributes(new VP8EncoderAttributes
                {
                    keyframeDistance = RecordVideoConstants.Vp8KeyframeDistance
                })
                : new VideoTrackEncoderAttributes(new H264EncoderAttributes
                {
                    gopSize = RecordVideoConstants.H264GopSize,
                    numConsecutiveBFrames = RecordVideoConstants.H264ConsecutiveBFrames,
                    profile = VideoEncodingProfile.H264High
                });

            attributes.frameRate = new MediaRational(frameRate);
            attributes.width = (uint)width;
            attributes.height = (uint)height;
            attributes.includeAlpha = false;
            attributes.bitRateMode = VideoQualityPolicy.ToBitrateMode(quality);
            return attributes;
        }
    }
}
