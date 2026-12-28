using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

using Newtonsoft.Json.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns the value that the user's code returned into JSON, a value that reads well as text into a JSON string.
    /// Reads Unity objects and runs the user's getters and iterators, so it must run on the main thread. One instance
    /// converts one value.
    /// </summary>
    internal sealed class ValueJsonConverter
    {
        // Both limits lie above what an answer meant to be read holds; they stop object graphs and endless sequences.
        internal const int MaxDepth = 10;
        internal const int MaxValues = 10000;

        // The values being opened, outermost first.
        private readonly List<object> _openValues = new();
        private readonly HashSet<Type> _sequenceTypes = new();
        private readonly List<string> _skippedMembers = new();
        private int _valueCount;
        private bool _reachedMaxValues;
        private bool _reachedMaxDepth;
        private bool _skippedRepeatedStruct;

        private ValueJsonConverter()
        {
        }

        internal static ConvertedValue Convert(object value)
        {
            ValueJsonConverter converter = new();
            JToken json = converter.ConvertValue(value);
            return new ConvertedValue(json, converter.DescribeOmitted());
        }

        private JToken ConvertValue(object value)
        {
            return TryConvertScalar(value)
                ?? (value is JToken json ? ConvertJson(json) : null)
                ?? UnityValueJson.TryConvert(value)
                ?? TryConvertUnfinishedTask(value)
                ?? TryConvertText(value)
                ?? Open(value);
        }

        private static JToken TryConvertScalar(object value)
        {
            return value switch
            {
                null => JValue.CreateNull(),
                ValuePartReader.ThrownPart thrown => new JValue(thrown.Description),
                bool boolean => new JValue(boolean),
                float number => new JValue(number),
                double number => new JValue(number),
                decimal number => new JValue(number),
                ulong number => new JValue(number),
                long or int or short or sbyte or uint or ushort or byte =>
                    new JValue(System.Convert.ToInt64(value, CultureInfo.InvariantCulture)),
                _ => null
            };
        }

        private static JToken TryConvertUnfinishedTask(object value)
        {
            return ValuePartReader.IsUnfinishedTask(value) ? new JValue("<Task: not finished>") : null;
        }

        private static JToken TryConvertText(object value)
        {
            string text = ValueText.TryRead(value);
            return text == null ? null : new JValue(text);
        }

        private JToken ConvertJson(JToken json)
        {
            if (json is JObject or JArray)
            {
                return Open(json);
            }

            // A JRaw may hold text that is not JSON and would break the answer it is written into.
            bool isPlainValue = json is JValue && json is not JRaw;
            return isPlainValue ? json.DeepClone() : new JValue(json.ToString());
        }

        private JToken Open(object value)
        {
            string typeName = value.GetType().Name;
            if (IsOpen(value))
            {
                return new JValue($"<{typeName} that contains this value>");
            }

            if (_openValues.Count >= MaxDepth)
            {
                _reachedMaxDepth = true;
                return new JValue($"<{typeName}: not opened>");
            }

            _openValues.Add(value);
            JToken json = ConvertParts(value);
            _openValues.RemoveAt(_openValues.Count - 1);
            return json;
        }

        private JToken ConvertParts(object value)
        {
            if (value is JObject json)
            {
                return ConvertJsonObject(json);
            }

            if (value is JArray jsonArray)
            {
                return ConvertItems(jsonArray);
            }

            if (value is Array { Rank: > 1 } array)
            {
                return ConvertDimension(array, new int[array.Rank], 0);
            }

            if (value is IEnumerable sequence)
            {
                return ConvertSequence(sequence);
            }

            return value is ITuple tuple ? ConvertTuple(tuple) : ConvertMembers(value);
        }

        private JToken ConvertSequence(IEnumerable sequence)
        {
            Type type = sequence.GetType();
            // Once per type: a list can hold many sequences of the same one.
            if (_sequenceTypes.Add(type))
            {
                _skippedMembers.AddRange(ValuePartReader.FindMembersBesideItems(type));
            }

            if (ValuePartReader.TryReadGroupKey(sequence, out object key))
            {
                return ConvertGroup(key, sequence);
            }

            return ValuePartReader.IsDictionary(type)
                ? ConvertDictionary(sequence)
                : ConvertItems(ValuePartReader.ReadItems(sequence));
        }

        private JObject ConvertGroup(object key, IEnumerable items)
        {
            JObject result = new();
            if (TryTakeValue())
            {
                result["Key"] = ConvertValue(key);
            }

            if (TryTakeValue())
            {
                result["Items"] = ConvertItems(ValuePartReader.ReadItems(items));
            }

            return result;
        }

        private JObject ConvertJsonObject(JObject source)
        {
            JObject result = new();
            foreach (JProperty property in source.Properties())
            {
                if (!TryTakeValue())
                {
                    break;
                }

                result[property.Name] = ConvertValue(property.Value);
            }

            return result;
        }

        private JArray ConvertDimension(Array array, int[] indices, int dimension)
        {
            JArray result = new();
            bool isInnermost = dimension == array.Rank - 1;
            for (int i = array.GetLowerBound(dimension); i <= array.GetUpperBound(dimension); i++)
            {
                if (!TryTakeValue())
                {
                    break;
                }

                indices[dimension] = i;
                result.Add(isInnermost
                    ? ConvertValue(array.GetValue(indices))
                    : ConvertDimension(array, indices, dimension + 1));
            }

            return result;
        }

        private JArray ConvertItems(IEnumerable<object> items)
        {
            JArray result = new();
            foreach (object item in items)
            {
                if (!TryTakeValue())
                {
                    break;
                }

                result.Add(ConvertValue(item));
            }

            return result;
        }

        private JToken ConvertDictionary(IEnumerable dictionary)
        {
            List<object> entries = new();
            foreach (object entry in ValuePartReader.ReadItems(dictionary))
            {
                entries.Add(entry);
                if (entries.Count > MaxValues - _valueCount)
                {
                    // One more than fits, so that converting them notices the cut.
                    break;
                }
            }

            List<KeyValuePair<string, object>> namedValues = TryNameEntries(entries);
            if (namedValues == null)
            {
                return ConvertItems(entries);
            }

            JObject result = new();
            foreach (KeyValuePair<string, object> namedValue in namedValues)
            {
                if (!TryTakeValue())
                {
                    break;
                }

                result[namedValue.Key] = ConvertValue(namedValue.Value);
            }

            return result;
        }

        // Returns null when a key is structured or two keys have the same text: a JSON object would lose entries.
        private static List<KeyValuePair<string, object>> TryNameEntries(List<object> entries)
        {
            List<KeyValuePair<string, object>> namedValues = new(entries.Count);
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (object entry in entries)
            {
                if (entry is null or ValuePartReader.ThrownPart)
                {
                    return null;
                }

                (object key, object value) = SplitEntry(entry);
                string name = TryNameKey(key);
                if (name == null || !names.Add(name))
                {
                    return null;
                }

                namedValues.Add(new KeyValuePair<string, object>(name, value));
            }

            return namedValues;
        }

        private static (object Key, object Value) SplitEntry(object entry)
        {
            if (entry is DictionaryEntry pair)
            {
                return (pair.Key, pair.Value);
            }

            Type type = entry.GetType();
            return (type.GetProperty("Key").GetValue(entry), type.GetProperty("Value").GetValue(entry));
        }

        private static string TryNameKey(object key)
        {
            if (key == null || UnityValueJson.TryConvert(key) != null)
            {
                return null;
            }

            return TryConvertScalar(key) == null
                ? ValueText.TryRead(key)
                : System.Convert.ToString(key, CultureInfo.InvariantCulture);
        }

        private JObject ConvertTuple(ITuple tuple)
        {
            JObject result = new();
            for (int i = 0; i < tuple.Length && TryTakeValue(); i++)
            {
                result[$"Item{i + 1}"] = ConvertValue(tuple[i]);
            }

            return result;
        }

        private JToken ConvertMembers(object owner)
        {
            JObject result = new();
            foreach (ValuePartReader.Member member in ValuePartReader.ReadMembers(owner))
            {
                if (!TryTakeValue())
                {
                    return result;
                }

                result[member.Name] = member.IsProperty && IsStructAlreadyOpen(member.Value)
                    ? SkipRepeatedStruct(member.Value, owner)
                    : ConvertValue(member.Value);
            }

            // Without a public member the type name says more than an empty object.
            return result.Count == 0 ? new JValue(ValueText.Read(owner)) : result;
        }

        private JValue SkipRepeatedStruct(object value, object owner)
        {
            _skippedRepeatedStruct = true;
            return new JValue($"<{value.GetType().Name} in {owner.GetType().Name}: not opened>");
        }

        // A struct cannot store its own type, so a property that leads back to it computes a new value every time
        // and would never end. Only the unbroken run of structs around the property counts: past an object or a list
        // the same type can be stored data.
        private bool IsStructAlreadyOpen(object value)
        {
            if (value is not ValueType)
            {
                return false;
            }

            for (int i = _openValues.Count - 1; i >= 0 && _openValues[i] is ValueType; i--)
            {
                if (_openValues[i].GetType() == value.GetType())
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsOpen(object value)
        {
            foreach (object openValue in _openValues)
            {
                if (ReferenceEquals(openValue, value))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryTakeValue()
        {
            if (_valueCount == MaxValues)
            {
                _reachedMaxValues = true;
                return false;
            }

            _valueCount++;
            return true;
        }

        private string DescribeOmitted()
        {
            List<string> parts = new();
            if (_reachedMaxValues)
            {
                parts.Add($"everything after the first {MaxValues} values");
            }

            if (_reachedMaxDepth)
            {
                parts.Add($"values nested deeper than {MaxDepth} levels, marked '<Type: not opened>'");
            }

            if (_skippedRepeatedStruct)
            {
                parts.Add("properties that return their own struct type again, marked '<Type in Type: not opened>'");
            }

            if (_skippedMembers.Count > 0)
            {
                parts.Add($"members of a sequence besides its items: {string.Join(", ", _skippedMembers)}");
            }

            return parts.Count == 0
                ? null
                : $"Left out of Result: {string.Join("; ", parts)}. Return only the values you need.";
        }
    }
}
