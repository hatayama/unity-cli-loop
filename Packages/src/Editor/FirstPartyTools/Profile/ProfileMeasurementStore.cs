using System;
using System.IO;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps the last measurement of frames for --compare. In a file, because a compile and an Editor restart lie between
    /// a measurement and the one after the fix.
    /// </summary>
    internal sealed class ProfileMeasurementStore
    {
        private const string FileName = "last-profile.json";

        private readonly string _directory;

        internal ProfileMeasurementStore(string directory)
        {
            if (string.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("The store needs a directory.", nameof(directory));
            }

            _directory = directory;
        }

        internal static ProfileMeasurementStore ForProject()
        {
            return new ProfileMeasurementStore(
                Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), UnityCliLoopConstants.ULOOP_DIR));
        }

        /// <summary>
        /// Returns the last measurement, or null when there is none that can be read: the file is only a convenience, and
        /// one that another version wrote or that is damaged is the same as none.
        /// </summary>
        internal ProfileMeasurement Read()
        {
            string path = Path.Combine(_directory, FileName);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                ProfileMeasurement measurement = JsonConvert.DeserializeObject<ProfileMeasurement>(File.ReadAllText(path));
                return measurement?.Conditions == null || measurement.Numbers == null ? null : measurement;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal void Write(ProfileMeasurement measurement)
        {
            if (measurement == null)
            {
                throw new ArgumentNullException(nameof(measurement));
            }

            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, FileName), JsonConvert.SerializeObject(measurement));
        }
    }
}
