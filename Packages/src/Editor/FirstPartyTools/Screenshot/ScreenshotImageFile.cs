using System;
using System.IO;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes the only image of a capture that renders something by itself, such as a prefab or one camera.
    /// </summary>
    internal static class ScreenshotImageFile
    {
        /// <summary>
        /// Saves the image where the request asks for it and describes the file; what the image's pixels mean is left to
        /// the caller.
        /// </summary>
        /// <param name="defaultStem">File name before the timestamp, used when the request chooses no name</param>
        internal static ScreenshotInfo Save(Texture2D texture, string defaultStem, ScreenshotSchema request)
        {
            string outputDirectory = ScreenshotFileWriter.EnsureOutputDirectoryExists(request.OutputDirectory);
            string fileName = ScreenshotFileNames.Build(
                request.OutputFileName,
                ScreenshotFileWriter.SanitizeFileName(defaultStem),
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"),
                0,
                1);
            string path = Path.Combine(outputDirectory, fileName);
            ScreenshotFileWriter.SaveTextureAsPng(texture, path);
            // Only the package default folder is pruned; files in a user-specified OutputDirectory are never deleted.
            if (string.IsNullOrEmpty(request.OutputDirectory))
            {
                OutputFileRetention.DeleteOldestBeyondLimit(outputDirectory, "*.png");
            }

            return new ScreenshotInfo
            {
                ImagePath = path,
                FileSizeBytes = new FileInfo(path).Length,
                Width = texture.width,
                Height = texture.height,
                ResolutionScale = request.ResolutionScale
            };
        }
    }
}
