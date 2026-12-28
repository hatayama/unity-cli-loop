using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the parts of a returned value: the items of a sequence and the public members of an object. Reading runs
    /// the caller's code, so a part that throws is handed on as a ThrownPart instead of ending the read.
    /// </summary>
    internal static class SnippetResultReader
    {
        // What a collection says about its items; a dictionary's keys and values are its items.
        private static readonly HashSet<string> SequenceMembers = new(StringComparer.Ordinal)
        {
            "Count", "Length", "Capacity", "IsReadOnly", "IsFixedSize", "IsSynchronized", "SyncRoot", "Keys", "Values"
        };

        /// <summary>
        /// Stands for a part whose reading threw.
        /// </summary>
        internal sealed class ThrownPart
        {
            internal ThrownPart(string description)
            {
                Description = description;
            }

            internal string Description { get; }
        }

        /// <summary>
        /// One public member of an object with its value.
        /// </summary>
        internal readonly struct Member
        {
            internal Member(string name, object value, bool isProperty)
            {
                Name = name;
                Value = value;
                IsProperty = isProperty;
            }

            internal string Name { get; }

            internal object Value { get; }

            internal bool IsProperty { get; }
        }

        /// <summary>
        /// Whether the value is a task that still runs. Its Result getter waits for the end, which never comes when
        /// the task needs the main thread that is reading it.
        /// </summary>
        internal static bool IsUnfinishedTask(object value)
        {
            Type type = value.GetType();
            bool isTask = value is Task
                || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>));
            return isTask && !(bool)type.GetProperty(nameof(Task.IsCompleted)).GetValue(value);
        }

        /// <summary>
        /// Whether the type is a dictionary of any kind.
        /// </summary>
        internal static bool IsDictionary(Type type)
        {
            return typeof(IDictionary).IsAssignableFrom(type)
                || FindInterface(type, typeof(IDictionary<,>)) != null
                || FindInterface(type, typeof(IReadOnlyDictionary<,>)) != null;
        }

        /// <summary>
        /// Gives the key of a group, as GroupBy and ToLookup produce them, and returns false for any other sequence.
        /// </summary>
        internal static bool TryReadGroupKey(IEnumerable sequence, out object key)
        {
            Type grouping = FindInterface(sequence.GetType(), typeof(IGrouping<,>));
            key = grouping == null
                ? null
                : ReadProperty(grouping.GetProperty(nameof(IGrouping<object, object>.Key)), sequence);
            return grouping != null;
        }

        /// <summary>
        /// Names the public members that a sequence class adds to its items, such as "Inventory.Gold". Members of the
        /// framework's collections, and those that only describe the items or are shown with them, do not count.
        /// </summary>
        internal static IReadOnlyList<string> FindMembersBesideItems(Type sequenceType)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            bool isGroup = FindInterface(sequenceType, typeof(IGrouping<,>)) != null;
            List<string> names = new();
            for (Type type = sequenceType; type != null && !IsFrameworkType(type); type = type.BaseType)
            {
                foreach (MemberInfo member in type.GetMembers(flags))
                {
                    bool isShown = SequenceMembers.Contains(member.Name)
                        || (isGroup && member.Name == nameof(IGrouping<object, object>.Key));
                    string name = $"{sequenceType.Name}.{member.Name}";
                    // An overridden or hidden member is found on every level that declares it.
                    if (!isShown && IsReadableMember(member) && !names.Contains(name))
                    {
                        names.Add(name);
                    }
                }
            }

            return names;
        }

        private static bool IsFrameworkType(Type type)
        {
            string name = type.Namespace ?? string.Empty;
            return name == "System"
                || name.StartsWith("System.", StringComparison.Ordinal)
                || name == "Unity.Collections"
                || name.StartsWith("Unity.Collections.", StringComparison.Ordinal);
        }

        private static bool IsReadableMember(MemberInfo member)
        {
            return member is FieldInfo || (member is PropertyInfo property && IsReadableProperty(property));
        }

        private static bool IsReadableProperty(PropertyInfo property)
        {
            return property.GetGetMethod() != null && property.GetIndexParameters().Length == 0;
        }

        private static Type FindInterface(Type type, Type genericDefinition)
        {
            foreach (Type candidate in type.GetInterfaces())
            {
                if (candidate.IsGenericType && candidate.GetGenericTypeDefinition() == genericDefinition)
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Hands out the items one by one, so a caller that stops early never waits for an endless sequence.
        /// </summary>
        internal static IEnumerable<object> ReadItems(IEnumerable source)
        {
            IEnumerator enumerator = null;
            try
            {
                while (true)
                {
                    bool hasItem;
                    object item = null;
                    try
                    {
                        enumerator ??= source.GetEnumerator();
                        hasItem = enumerator.MoveNext();
                        item = hasItem ? enumerator.Current : null;
                    }
                    catch (Exception exception)
                    {
                        hasItem = false;
                        item = new ThrownPart(SnippetResultText.DescribeThrown(exception));
                    }

                    if (item is ThrownPart || hasItem)
                    {
                        yield return item;
                    }

                    if (!hasItem)
                    {
                        yield break;
                    }
                }
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }
        }

        /// <summary>
        /// Hands out the public instance fields and the readable public properties, each name once.
        /// </summary>
        internal static IEnumerable<Member> ReadMembers(object owner)
        {
            // A member hidden by a derived type comes after the one that hides it.
            HashSet<string> names = new(StringComparer.Ordinal);
            Type type = owner.GetType();
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (names.Add(field.Name))
                {
                    yield return new Member(field.Name, field.GetValue(owner), false);
                }
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (IsReadableProperty(property) && names.Add(property.Name))
                {
                    yield return new Member(property.Name, ReadProperty(property, owner), true);
                }
            }
        }

        private static object ReadProperty(PropertyInfo property, object owner)
        {
            if (property.PropertyType.IsByRefLike)
            {
                // Such a value cannot become an object, and asking for it can take the Mono runtime down.
                return new ThrownPart($"<{property.PropertyType.Name}: cannot be read>");
            }

            try
            {
                return property.GetValue(owner);
            }
            catch (Exception exception)
            {
                return new ThrownPart(SnippetResultText.DescribeThrown(exception));
            }
        }
    }
}
