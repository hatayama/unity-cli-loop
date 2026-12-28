using Newtonsoft.Json.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Gives Unity's value types one JSON shape for every tool that shows values. Their own ToString rounds, and
    /// their public properties include computed ones that return the same type again.
    /// </summary>
    internal static class UnityValueJson
    {
        /// <summary>
        /// Returns the value as JSON with full precision, or null when the value is not one of Unity's value types.
        /// </summary>
        internal static JToken TryConvert(object value)
        {
            return TryConvertVector(value) ?? TryConvertColorOrArea(value) ?? TryConvertCompound(value);
        }

        private static JToken TryConvertVector(object value)
        {
            return value switch
            {
                Vector2 v => new JObject { ["x"] = v.x, ["y"] = v.y },
                Vector3 v => FromVector3(v),
                Vector4 v => new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z, ["w"] = v.w },
                Vector2Int v => new JObject { ["x"] = v.x, ["y"] = v.y },
                Vector3Int v => FromVector3Int(v),
                Quaternion q => FromQuaternion(q),
                _ => null
            };
        }

        private static JToken TryConvertColorOrArea(object value)
        {
            return value switch
            {
                Color c => new JObject { ["r"] = c.r, ["g"] = c.g, ["b"] = c.b, ["a"] = c.a },
                Color32 c => new JObject { ["r"] = c.r, ["g"] = c.g, ["b"] = c.b, ["a"] = c.a },
                Rect r => new JObject { ["x"] = r.x, ["y"] = r.y, ["width"] = r.width, ["height"] = r.height },
                RectInt r => new JObject { ["x"] = r.x, ["y"] = r.y, ["width"] = r.width, ["height"] = r.height },
                Bounds b => new JObject { ["center"] = FromVector3(b.center), ["size"] = FromVector3(b.size) },
                BoundsInt b => new JObject
                {
                    ["position"] = FromVector3Int(b.position),
                    ["size"] = FromVector3Int(b.size)
                },
                _ => null
            };
        }

        private static JToken TryConvertCompound(object value)
        {
            return value switch
            {
                Matrix4x4 m => FromMatrix(m),
                Ray r => new JObject { ["origin"] = FromVector3(r.origin), ["direction"] = FromVector3(r.direction) },
                Ray2D r => new JObject
                {
                    ["origin"] = TryConvertVector(r.origin),
                    ["direction"] = TryConvertVector(r.direction)
                },
                Plane p => new JObject { ["normal"] = FromVector3(p.normal), ["distance"] = p.distance },
                Pose p => new JObject
                {
                    ["position"] = FromVector3(p.position),
                    ["rotation"] = FromQuaternion(p.rotation)
                },
                Keyframe k => FromKeyframe(k),
                _ => null
            };
        }

        private static JObject FromVector3(Vector3 v)
        {
            return new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
        }

        private static JObject FromVector3Int(Vector3Int v)
        {
            return new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
        }

        private static JObject FromQuaternion(Quaternion q)
        {
            return new JObject
            {
                ["x"] = q.x,
                ["y"] = q.y,
                ["z"] = q.z,
                ["w"] = q.w,
                ["eulerAngles"] = FromVector3(q.eulerAngles)
            };
        }

        private static JArray FromMatrix(Matrix4x4 matrix)
        {
            JArray rows = new();
            for (int row = 0; row < 4; row++)
            {
                Vector4 values = matrix.GetRow(row);
                rows.Add(new JArray(values.x, values.y, values.z, values.w));
            }

            return rows;
        }

        private static JObject FromKeyframe(Keyframe key)
        {
            JObject json = new()
            {
                ["time"] = key.time,
                ["value"] = key.value,
                ["inTangent"] = key.inTangent,
                ["outTangent"] = key.outTangent
            };
            if (key.weightedMode == WeightedMode.None)
            {
                // The weights have no effect then.
                return json;
            }

            json["weightedMode"] = key.weightedMode.ToString();
            json["inWeight"] = key.inWeight;
            json["outWeight"] = key.outWeight;
            return json;
        }
    }
}
