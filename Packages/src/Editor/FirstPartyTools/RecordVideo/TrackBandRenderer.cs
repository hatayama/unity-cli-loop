using System;
using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Draws the band's text into a pixel array laid out like Unity's raw texture data: rows bottom-up, so the
    /// band's top line is the array's last row. Every pixel is rewritten on each call, so no digit from the
    /// previous frame can remain.
    /// </summary>
    internal static class TrackBandRenderer
    {
        internal static readonly Color32 BackgroundColor = new Color32(24, 24, 24, 255);
        internal static readonly Color32 HeaderColor = new Color32(160, 160, 160, 255);
        internal static readonly Color32 TextColor = new Color32(235, 235, 235, 255);

        internal static void Render(TrackBandLayout layout, Color32[] band, string header, IReadOnlyList<string> cells)
        {
            if (band.Length != layout.Width * layout.Height)
            {
                throw new ArgumentException("band must hold exactly width x band height pixels.", nameof(band));
            }

            for (int i = 0; i < band.Length; i++)
            {
                band[i] = BackgroundColor;
            }

            DrawText(layout, band, header, layout.Padding, layout.Padding, HeaderColor);
            for (int track = 0; track < cells.Count; track++)
            {
                int row = track / layout.Columns;
                int column = track % layout.Columns;
                int left = layout.Padding + column * layout.ColumnWidth;
                int top = layout.Padding + (row + 1) * layout.LineHeight;
                DrawText(layout, band, cells[track], left, top, TextColor);
            }
        }

        // left/top are in pixels from the band's top-left corner.
        private static void DrawText(TrackBandLayout layout, Color32[] band, string text, int left, int top, Color32 color)
        {
            for (int index = 0; index < text.Length; index++)
            {
                int glyphLeft = left + index * layout.GlyphAdvance;
                if (glyphLeft + TrackBandFont.GlyphWidth * layout.Scale > layout.Width)
                {
                    return;
                }

                DrawGlyph(layout, band, text[index], glyphLeft, top, color);
            }
        }

        private static void DrawGlyph(TrackBandLayout layout, Color32[] band, char character, int left, int top, Color32 color)
        {
            int scale = layout.Scale;
            for (int y = 0; y < TrackBandFont.GlyphHeight; y++)
            {
                for (int x = 0; x < TrackBandFont.GlyphWidth; x++)
                {
                    if (!TrackBandFont.IsInked(character, x, y))
                    {
                        continue;
                    }

                    FillBlock(layout, band, left + x * scale, top + y * scale, color);
                }
            }
        }

        private static void FillBlock(TrackBandLayout layout, Color32[] band, int left, int top, Color32 color)
        {
            int scale = layout.Scale;
            for (int dy = 0; dy < scale; dy++)
            {
                int rawRow = layout.Height - 1 - (top + dy);
                if (rawRow < 0)
                {
                    return;
                }

                int rowStart = rawRow * layout.Width;
                for (int dx = 0; dx < scale; dx++)
                {
                    band[rowStart + left + dx] = color;
                }
            }
        }
    }
}
