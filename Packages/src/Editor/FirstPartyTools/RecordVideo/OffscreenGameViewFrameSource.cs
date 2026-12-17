using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Frame source for an Editor with no Play Mode view, batch or GUI: each frame renders the Game cameras offscreen and
    /// reads them back. All frames render in one paint, which disposing the source closes.
    /// </summary>
    internal sealed class OffscreenGameViewFrameSource : IGameViewFrameSource
    {
        private readonly float _resolutionScale;
        private readonly OffscreenViewPaint _paint = new OffscreenViewPaint();

        internal OffscreenGameViewFrameSource(float resolutionScale)
        {
            _resolutionScale = resolutionScale;
        }

        public bool IsSourceClosed => false;

        public bool TryReadFrame(Texture2D destination)
        {
            // Why check the size first: a Game view opened mid-recording can change the size, and rendering a frame
            // that is then discarded would spend a full camera pass on every frame.
            Vector2Int size = OffscreenGameRender.GetRenderSize();
            if (!VideoFrameSizePolicy.MatchesEncoderSize(
                    size.x,
                    size.y,
                    _resolutionScale,
                    destination.width,
                    destination.height))
            {
                return false;
            }

            // Why temporary: each frame needs the render only for this read, so the pool keeps no texture alive between frames.
            RenderTexture renderTexture = OffscreenGameRender.RenderToTemporary(_paint);
            try
            {
                PlayModeViewReadback.ReadUpright(renderTexture, destination);
                return true;
            }
            finally
            {
                OffscreenGameRender.Release(renderTexture);
            }
        }

        public void Dispose()
        {
            _paint.Dispose();
        }
    }
}
