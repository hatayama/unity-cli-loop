using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Decides which cameras a --camera value means, and gives every camera a value that means only that camera.
    /// A value is a name or, with a slash in it, a path from the scene root, both compared letter by letter. "#2" after
    /// either one picks the second of several matches.
    /// </summary>
    internal sealed class SceneCameraSelector
    {
        private const char PathSeparator = '/';
        private const char NumberSeparator = '#';

        private readonly IReadOnlyList<SceneCameraEntry> _cameras;

        internal SceneCameraSelector(IReadOnlyList<SceneCameraEntry> cameras)
        {
            _cameras = cameras ?? throw new ArgumentNullException(nameof(cameras));
        }

        /// <summary>
        /// Indexes of the cameras the value means, in the order the cameras were given: none, the one, or several that the
        /// value cannot tell apart.
        /// </summary>
        internal int[] FindMatches(string value)
        {
            int[] matches = FindByNameOrPath(value);
            // Why the whole value first: a camera may itself be called "Cam#2".
            return matches.Length > 0 ? matches : FindByNumber(value);
        }

        /// <summary>
        /// The shortest value that <see cref="FindMatches"/> turns back into this camera alone.
        /// </summary>
        internal string CreateValue(int index)
        {
            string path = _cameras[index].Path;
            // Why a slash in front: the path of a root camera is only its name, which cameras further down can have too.
            // An empty path would mean that no camera was asked for.
            bool pathIsEnough = path.Length > 0 && FindByNameOrPath(path).All(match => _cameras[match].Path == path);
            string value = pathIsEnough ? path : PathSeparator + path;
            int[] matches = FindByNameOrPath(value);
            if (matches.Length == 1)
            {
                return value;
            }

            string number = (Array.IndexOf(matches, index) + 1).ToString(CultureInfo.InvariantCulture);
            // Why zeros in front: another camera may be called "Cam#2", and its name would win over the number.
            while (FindByNameOrPath(value + NumberSeparator + number).Length > 0)
            {
                number = "0" + number;
            }

            return value + NumberSeparator + number;
        }

        private int[] FindByNameOrPath(string value)
        {
            bool isPath = value.IndexOf(PathSeparator) >= 0;
            return Enumerable.Range(0, _cameras.Count)
                .Where(index => isPath
                    ? _cameras[index].Path == value || PathSeparator + _cameras[index].Path == value
                    : _cameras[index].Name == value)
                .ToArray();
        }

        private int[] FindByNumber(string value)
        {
            int separator = value.LastIndexOf(NumberSeparator);
            if (separator < 0
                || !int.TryParse(
                    value.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                return Array.Empty<int>();
            }

            int[] matches = FindByNameOrPath(value.Substring(0, separator));
            return number >= 1 && number <= matches.Length ? new[] { matches[number - 1] } : Array.Empty<int>();
        }
    }
}
