using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the Play Mode view RenderTexture into a reusable RGBA32 destination.
    /// </summary>
    internal sealed class PlayModeViewFrameSource : IGameViewFrameSource
    {
        private readonly float _resolutionScale;

        internal PlayModeViewFrameSource(float resolutionScale)
        {
            _resolutionScale = resolutionScale;
        }

        public bool IsSourceClosed => false;

        public bool TryReadFrame(Texture2D destination)
        {
            RenderTexture renderTexture = GameViewBridge.GetRenderTexture();
            if (renderTexture == null)
            {
                return false;
            }

            if (!VideoFrameSizePolicy.MatchesEncoderSize(
                    renderTexture.width,
                    renderTexture.height,
                    _resolutionScale,
                    destination.width,
                    destination.height))
            {
                return false;
            }

            PlayModeViewReadback.ReadUpright(renderTexture, destination);
            return true;
        }

        // Why empty: the view and its render texture belong to Unity.
        public void Dispose()
        {
        }
    }
}
