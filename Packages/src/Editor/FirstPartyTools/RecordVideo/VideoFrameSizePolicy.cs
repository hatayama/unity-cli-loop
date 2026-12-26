using System;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Picks the encoder size for a source: a scaled recording rounds down to even, and an unscaled one rounds
    /// up to even so every source pixel stays as it is, with one padding line on an odd side.
    /// </summary>
    internal static class VideoFrameSizePolicy
    {
        internal static int RoundDownToEven(int size)
        {
            return size & ~1;
        }

        internal static (int Width, int Height) Resolve(
            int sourceWidth,
            int sourceHeight,
            float scale)
        {
            Debug.Assert(scale > 0f, "scale must be positive.");
            int scaledWidth = FloorScaled(sourceWidth, scale);
            int scaledHeight = FloorScaled(sourceHeight, scale);
            // Why round up when unscaled: shrinking an odd side by one line resamples the whole image, which
            // blurs exactly the one-pixel lines an unscaled recording is taken to check.
            if (scaledWidth == sourceWidth && scaledHeight == sourceHeight)
            {
                return (RoundUpToEven(sourceWidth), RoundUpToEven(sourceHeight));
            }

            return (RoundDownToEven(scaledWidth), RoundDownToEven(scaledHeight));
        }

        // Whether a source is copied into the capture unscaled, leaving any extra line as padding.
        internal static bool IsUnscaledCopy(int sourceWidth, int sourceHeight, int captureWidth, int captureHeight)
        {
            return captureWidth >= sourceWidth && captureHeight >= sourceHeight;
        }

        // Says why an unscaled recording is a line wider or taller than its source; null when it is not.
        internal static string DescribePadding(int sourceWidth, int sourceHeight, int captureWidth, int captureHeight)
        {
            if (!IsUnscaledCopy(sourceWidth, sourceHeight, captureWidth, captureHeight))
            {
                return null;
            }

            bool paddedWidth = captureWidth > sourceWidth;
            bool paddedHeight = captureHeight > sourceHeight;
            if (!paddedWidth && !paddedHeight)
            {
                return null;
            }

            string added = paddedWidth && paddedHeight
                ? "one black column on the right and one black row at the bottom were added"
                : paddedWidth ? "one black column on the right was added" : "one black row at the bottom was added";
            return $"The source is {sourceWidth}x{sourceHeight}, so {added}; the image itself is not scaled.";
        }

        private static int RoundUpToEven(int size)
        {
            return size + (size & 1);
        }

        internal static bool MatchesCaptureSize(
            int sourceWidth,
            int sourceHeight,
            float scale,
            int captureWidth,
            int captureHeight)
        {
            (int width, int height) resolved = Resolve(sourceWidth, sourceHeight, scale);
            return resolved.width == captureWidth && resolved.height == captureHeight;
        }

        private static int FloorScaled(int sourceSize, float scale)
        {
            // Float and double products both cross integer boundaries: 1280*0.9f
            // floors to 1151 in double, 1286*0.125972f rounds to 162 in float.
            // (decimal)float keeps the caller's 7 significant digits so 1152 and 160 both come out.
            return (int)Math.Floor(sourceSize * (decimal)scale);
        }
    }
}
