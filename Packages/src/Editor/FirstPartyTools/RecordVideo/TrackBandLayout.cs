using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Geometry of the value band below the game image, fixed when the recording starts: a time line, then
    /// one <c>label=value</c> cell per track in one or two columns. Sizes scale with the video width so the
    /// text stays readable in a 1080p video. Values get their room first; labels are shortened from the left.
    /// </summary>
    internal sealed class TrackBandLayout
    {
        internal const int GlyphAdvanceUnits = TrackBandFont.GlyphWidth + 1;
        internal const int LineHeightUnits = TrackBandFont.GlyphHeight + 3;
        internal const int PaddingUnits = 4;
        internal const int ColumnGapGlyphs = 2;
        internal const int MaxValueGlyphs = 12;
        internal const int MinLabelGlyphs = 4;
        internal const int MinValueGlyphs = 8;
        internal const int TwoColumnMinGlyphs = 20;
        internal const int ReferenceWidth = 640;

        private readonly IReadOnlyList<string> _labels;

        private TrackBandLayout(int width, int scale, int columns, int rows, int cellGlyphs, int height, IReadOnlyList<string> labels)
        {
            Width = width;
            Scale = scale;
            Columns = columns;
            Rows = rows;
            CellGlyphs = cellGlyphs;
            Height = height;
            _labels = labels;
        }

        internal int Width { get; }

        /// <summary>Integer pixel scale of every glyph and spacing.</summary>
        internal int Scale { get; }

        internal int Columns { get; }

        /// <summary>Rows of track cells, not counting the time line.</summary>
        internal int Rows { get; }

        /// <summary>How many glyphs one cell can hold.</summary>
        internal int CellGlyphs { get; }

        /// <summary>Band height in pixels; always even, as H.264 needs.</summary>
        internal int Height { get; }

        internal int TrackCount => _labels.Count;

        internal int Padding => PaddingUnits * Scale;

        internal int LineHeight => LineHeightUnits * Scale;

        internal int GlyphAdvance => GlyphAdvanceUnits * Scale;

        internal int ColumnWidth => (CellGlyphs + ColumnGapGlyphs) * GlyphAdvance;

        internal static TrackBandLayoutResult Create(int width, IReadOnlyList<string> labels)
        {
            if (labels == null || labels.Count == 0)
            {
                throw new ArgumentException("a band needs at least one track.", nameof(labels));
            }

            int scale = Math.Max(1, width / ReferenceWidth);
            int usableGlyphs = (width - 2 * PaddingUnits * scale) / (GlyphAdvanceUnits * scale);
            int twoColumnGlyphs = (usableGlyphs - ColumnGapGlyphs) / 2;
            int columns = twoColumnGlyphs >= TwoColumnMinGlyphs && labels.Count > 1 ? 2 : 1;
            int cellGlyphs = columns == 2 ? twoColumnGlyphs : usableGlyphs;
            if (cellGlyphs < MinLabelGlyphs + 1 + MinValueGlyphs)
            {
                return TrackBandLayoutResult.Failure(
                    $"the recording is {width} px wide, too narrow to show --track values below it; "
                    + "record a larger Game view or raise --resolution-scale.");
            }

            int rows = (labels.Count + columns - 1) / columns;
            int height = 2 * PaddingUnits * scale + (rows + 1) * LineHeightUnits * scale;
            height += height % 2;
            return TrackBandLayoutResult.Success(
                new TrackBandLayout(width, scale, columns, rows, cellGlyphs, height, labels));
        }

        /// <summary>
        /// The text of one track's cell, at most <see cref="CellGlyphs"/> characters.
        /// </summary>
        internal string FormatCell(int track, string value)
        {
            int valueRoom = Math.Min(MaxValueGlyphs, CellGlyphs - 1 - MinLabelGlyphs);
            string shownValue = value.Length <= valueRoom
                ? value
                : value.Substring(0, valueRoom - 3) + "...";
            int labelRoom = CellGlyphs - 1 - shownValue.Length;
            string label = _labels[track];
            string shownLabel = label.Length <= labelRoom
                ? label
                : ".." + label.Substring(label.Length - (labelRoom - 2));
            return shownLabel + "=" + shownValue;
        }
    }

    /// <summary>
    /// Either a band layout or why the recording is too narrow for one.
    /// </summary>
    internal sealed class TrackBandLayoutResult
    {
        private TrackBandLayoutResult(TrackBandLayout layout, string error)
        {
            Layout = layout;
            Error = error;
        }

        internal TrackBandLayout Layout { get; }

        internal string Error { get; }

        internal static TrackBandLayoutResult Success(TrackBandLayout layout)
        {
            return new TrackBandLayoutResult(layout, null);
        }

        internal static TrackBandLayoutResult Failure(string error)
        {
            return new TrackBandLayoutResult(null, error);
        }
    }
}
