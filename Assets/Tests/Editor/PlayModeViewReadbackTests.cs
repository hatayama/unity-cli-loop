using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies which way up the Play Mode view readback copies a render.
    /// </summary>
    public class PlayModeViewReadbackTests
    {
        private const int SIZE = 4;

        /// <summary>
        /// Verifies that a flipping read puts the source's bottom row at the top, on every graphics API.
        /// </summary>
        [Test]
        public void Read_WithVerticalFlip_SwapsTopAndBottomRows()
        {
            IgnoreOnNullGraphicsDevice();

            RowColors rows = ReadRedBottomBlueTopSource(
                (source, destination) => PlayModeViewReadback.Read(source, destination, true));

            Assert.That(rows.BottomIsRed, Is.False);
            Assert.That(rows.TopIsRed, Is.True);
        }

        /// <summary>
        /// Verifies that a read without the flip keeps the source's rows where they are, on every graphics API.
        /// </summary>
        [Test]
        public void Read_WithoutVerticalFlip_KeepsRowsInPlace()
        {
            IgnoreOnNullGraphicsDevice();

            RowColors rows = ReadRedBottomBlueTopSource(
                (source, destination) => PlayModeViewReadback.Read(source, destination, false));

            Assert.That(rows.BottomIsRed, Is.True);
            Assert.That(rows.TopIsRed, Is.False);
        }

        /// <summary>
        /// Verifies that the upright read flips the render exactly when the graphics API's UVs start at the top,
        /// matching how the Game view draws it.
        /// </summary>
        [Test]
        public void ReadUpright_FlipsOnlyWhenGraphicsUvStartsAtTop()
        {
            IgnoreOnNullGraphicsDevice();

            RowColors rows = ReadRedBottomBlueTopSource(PlayModeViewReadback.ReadUpright);

            bool expectFlipped = SystemInfo.graphicsUVStartsAtTop;
            Assert.That(rows.BottomIsRed, Is.EqualTo(!expectFlipped));
            Assert.That(rows.TopIsRed, Is.EqualTo(expectFlipped));
        }

        // Why ignore: Blit does not run on the Null graphics device (-nographics), so nothing would be read.
        private static void IgnoreOnNullGraphicsDevice()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Blit does not run on the Null graphics device.");
            }
        }

        // Reads a source whose bottom half is red and top half is blue, and reports which rows came out red.
        // Restores RenderTexture.active before releasing the source, because Blit leaves the source active.
        private static RowColors ReadRedBottomBlueTopSource(Action<RenderTexture, Texture2D> read)
        {
            Texture2D source = new(SIZE, SIZE, TextureFormat.RGB24, false);
            for (int y = 0; y < SIZE; y++)
            {
                Color32 rowColor = y < SIZE / 2 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                for (int x = 0; x < SIZE; x++)
                {
                    source.SetPixel(x, y, rowColor);
                }
            }

            source.Apply();

            RenderTextureDescriptor descriptor = new(SIZE, SIZE, RenderTextureFormat.ARGB32, 0);
            descriptor.sRGB = true;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture sourceRt = RenderTexture.GetTemporary(descriptor);
            Texture2D destination = new(SIZE, SIZE, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, sourceRt);
                read(sourceRt, destination);
                return new RowColors(
                    IsRedDominant(destination.GetPixel(0, 0)),
                    IsRedDominant(destination.GetPixel(0, SIZE - 1)));
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(sourceRt);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(destination);
            }
        }

        // Compares channels coarsely so sRGB rounding on software rasterizers cannot flip the verdict.
        private static bool IsRedDominant(Color color)
        {
            return color.r > color.b;
        }

        private readonly struct RowColors
        {
            public readonly bool BottomIsRed;
            public readonly bool TopIsRed;

            public RowColors(bool bottomIsRed, bool topIsRed)
            {
                BottomIsRed = bottomIsRed;
                TopIsRed = topIsRed;
            }
        }
    }
}
