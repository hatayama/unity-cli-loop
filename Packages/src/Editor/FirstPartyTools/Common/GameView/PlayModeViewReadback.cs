using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads a Play Mode view render into a Texture2D with the image's top row at the top,
    /// the orientation the Game view shows on screen.
    /// </summary>
    internal static class PlayModeViewReadback
    {
        /// <summary>
        /// Copies the source render, scaled to the destination's size, into the destination
        /// so that the destination holds the image upright. Leaves RenderTexture.active unchanged.
        /// </summary>
        internal static void ReadUpright(RenderTexture source, Texture2D destination)
        {
            RenderTextureDescriptor uprightDescriptor = new RenderTextureDescriptor(
                destination.width,
                destination.height,
                source.format,
                0);
            // Why sRGB: Blit samples the source through sRGB decode in Linear color space, so the
            // destination must re-encode on write; ReadPixels copies raw destination bytes, which
            // image viewers and encoders interpret as sRGB. In Gamma color space this flag is ignored.
            uprightDescriptor.sRGB = true;

            // Capture the caller's active target before Blit: Blit leaves the destination
            // assigned to RenderTexture.active, so saving afterwards would "restore" the
            // temporary itself and releasing it would warn about an active render texture.
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture upright = RenderTexture.GetTemporary(uprightDescriptor);
            try
            {
                // Unity's Game view flips the Play Mode render on screen only when the graphics API's
                // UVs start at the top (Direct3D, Metal, Vulkan); on OpenGL the render is already upright,
                // so flipping it there turned every capture upside down. The unflipped Blit stays because
                // it still re-encodes sRGB and scales to the destination size.
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    Graphics.Blit(source, upright, new Vector2(1f, -1f), new Vector2(0f, 1f));
                }
                else
                {
                    Graphics.Blit(source, upright);
                }

                RenderTexture.active = upright;
                destination.ReadPixels(new Rect(0, 0, destination.width, destination.height), 0, 0);
                destination.Apply();
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(upright);
            }
        }
    }
}
