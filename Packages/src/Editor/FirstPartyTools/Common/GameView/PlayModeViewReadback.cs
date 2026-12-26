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
        /// Copies the source render into the destination, flipped vertically when flipVertically is true:
        /// scaled down to a smaller destination, or unscaled into the top-left of a destination at least as large.
        /// Leaves RenderTexture.active unchanged.
        /// </summary>
        internal static void Read(RenderTexture source, Texture2D destination, bool flipVertically)
        {
            // Why copy unscaled into a larger destination: a recording rounds an odd side up to the even size its
            // encoder needs, and the extra line must stay padding rather than stretch the image by one line.
            bool unscaled = destination.width >= source.width && destination.height >= source.height;
            int readWidth = unscaled ? source.width : destination.width;
            int readHeight = unscaled ? source.height : destination.height;
            RenderTextureDescriptor readDescriptor = new RenderTextureDescriptor(
                readWidth,
                readHeight,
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
                // Row 0 is the bottom, so the image sits on top and any padding line is the bottom one.
                destination.ReadPixels(new Rect(0, 0, readWidth, readHeight), 0, destination.height - readHeight);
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
