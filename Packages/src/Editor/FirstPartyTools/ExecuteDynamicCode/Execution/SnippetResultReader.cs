using System;
using System.Collections;
using System.Collections.Generic;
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
                bool isReadable = property.GetGetMethod() != null && property.GetIndexParameters().Length == 0;
                if (isReadable && names.Add(property.Name))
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
