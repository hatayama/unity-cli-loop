using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Frame source for a batch Editor with no window: each frame renders the Game cameras offscreen and reads them back.
    /// </summary>
    internal sealed class OffscreenGameViewFrameSource : IGameViewFrameSource
    {
        private readonly float _resolutionScale;

        internal OffscreenGameViewFrameSource(float resolutionScale)
        {
            _resolutionScale = resolutionScale;
        }

        public bool IsSourceClosed => false;

        public bool TryReadFrame(Texture2D destination)
        {
            // Why temporary: each frame needs the render only for this read, so the pool keeps no texture alive between frames.
            RenderTexture renderTexture = OffscreenGameRender.RenderToTemporary();
            try
            {
                if (!VideoFrameSizePolicy.MatchesEncoderSize(
                        renderTexture.width,
                        renderTexture.height,
                        _resolutionScale,
                        destination.width,
                        destination.height))
                {
                    return false;
                }

                PlayModeViewFrameSource.ReadPlayModeViewTexture(renderTexture, destination);
                return true;
            }
            finally
            {
                OffscreenGameRender.Release(renderTexture);
            }
        }
    }
}
