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
            // Unity's Game view flips the Play Mode render on screen only when the graphics API's
            // UVs start at the top (Direct3D, Metal, Vulkan); on OpenGL the render is already upright,
            // so flipping it there turned every capture upside down.
            Read(source, destination, SystemInfo.graphicsUVStartsAtTop);
        }

        /// <summary>
        /// Copies the source render, scaled to the destination's size, into the destination,
        /// flipped vertically when flipVertically is true. Leaves RenderTexture.active unchanged.
        /// </summary>
        internal static void Read(RenderTexture source, Texture2D destination, bool flipVertically)
        {
            RenderTextureDescriptor readDescriptor = new RenderTextureDescriptor(
                destination.width,
                destination.height,
                source.format,
                0);
            // Why sRGB: Blit samples the source through sRGB decode in Linear color space, so the
            // destination must re-encode on write; ReadPixels copies raw destination bytes, which
            // image viewers and encoders interpret as sRGB. In Gamma color space this flag is ignored.
            readDescriptor.sRGB = true;

            // Capture the caller's active target before Blit: Blit leaves the destination
            // assigned to RenderTexture.active, so saving afterwards would "restore" the
            // temporary itself and releasing it would warn about an active render texture.
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture readTarget = RenderTexture.GetTemporary(readDescriptor);
            try
            {
                // The unflipped Blit stays because it still re-encodes sRGB and scales to the destination size.
                if (flipVertically)
                {
                    Graphics.Blit(source, readTarget, new Vector2(1f, -1f), new Vector2(0f, 1f));
                }
                else
                {
                    Graphics.Blit(source, readTarget);
                }

                RenderTexture.active = readTarget;
                destination.ReadPixels(new Rect(0, 0, destination.width, destination.height), 0, 0);
                destination.Apply();
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(readTarget);
            }
        }
    }
}
