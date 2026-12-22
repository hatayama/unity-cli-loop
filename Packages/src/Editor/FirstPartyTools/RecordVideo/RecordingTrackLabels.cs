using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Short names for tracks, shown in the video band and in the summary: the object's name plus the member
    /// chain (Player.velocity.y). Colliding labels get the component type, and if they still collide, the
    /// 1-based track number, so every label stays unique and stable for a given --track value.
    /// </summary>
    internal static class RecordingTrackLabels
    {
        internal static string[] Build(IReadOnlyList<RecordingTrackSpec> specs)
        {
            string[] labels = new string[specs.Count];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = Plain(specs[i]);
            }

            bool[] colliding = FindCollisions(labels);
            for (int i = 0; i < labels.Length; i++)
            {
                if (colliding[i])
                {
                    labels[i] = WithType(specs[i]);
                }
            }

            colliding = FindCollisions(labels);
            for (int i = 0; i < labels.Length; i++)
            {
                if (colliding[i])
                {
                    labels[i] = labels[i] + "#" + (i + 1);
                }
            }

            return labels;
        }

        private static string Plain(RecordingTrackSpec spec)
        {
            return LastSegment(spec) + "." + string.Join(".", spec.Members);
        }

        private static string WithType(RecordingTrackSpec spec)
        {
            return LastSegment(spec) + "." + ShortTypeName(spec.TypeName) + "." + string.Join(".", spec.Members);
        }

        private static string LastSegment(RecordingTrackSpec spec)
        {
            return spec.PathSegments[spec.PathSegments.Count - 1];
        }

        private static string ShortTypeName(string typeName)
        {
            int cut = typeName.LastIndexOfAny(new[] { '.', '+' });
            return cut < 0 ? typeName : typeName.Substring(cut + 1);
        }

        private static bool[] FindCollisions(string[] labels)
        {
            bool[] colliding = new bool[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                for (int j = i + 1; j < labels.Length; j++)
                {
                    if (labels[i] == labels[j])
                    {
                        colliding[i] = true;
                        colliding[j] = true;
                    }
                }
            }

            return colliding;
        }
    }
}
