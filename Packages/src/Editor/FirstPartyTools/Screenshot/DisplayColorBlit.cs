using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Copies a picture on the GPU without a change to the colors that a screen shows.
    /// </summary>
    internal static class DisplayColorBlit
    {
        /// <summary>
        /// Draws the source over the whole target, which may have another size.
        /// </summary>
        internal static void Copy(Texture source, RenderTexture target)
        {
            // Why not the blit alone: whether it encodes the colors for the target depends on a state that the last drawing
            // left behind, and in Linear color space the copy is too dark without the encoding.
            bool wroteSrgb = GL.sRGBWrite;
            GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Graphics.Blit(source, target);
            GL.sRGBWrite = wroteSrgb;
        }
    }
}
