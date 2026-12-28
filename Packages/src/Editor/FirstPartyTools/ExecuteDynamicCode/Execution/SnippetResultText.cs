using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Decides which returned values read well as text, and gives that text.
    /// </summary>
    internal static class SnippetResultText
    {
        /// <summary>
        /// Returns the value's text, or null when the value has to be opened to say anything.
        /// </summary>
        internal static string TryRead(object value)
        {
            if (IsAlwaysText(value))
            {
                return Read(value);
            }

            if (!HasWrittenToString(value))
            {
                return null;
            }

            string text = Read(value);
            return SaysMoreThanTheType(text, value.GetType()) ? text : null;
        }

        /// <summary>
        /// Returns the value's ToString text, or what it threw.
        /// </summary>
        internal static string Read(object value)
        {
            try
            {
                return value.ToString() ?? string.Empty;
            }
            catch (Exception exception)
            {
                // ToString is the caller's code; its failure must not hide the rest of the answer.
                return DescribeThrown(exception);
            }
        }

        internal static string DescribeThrown(Exception exception)
        {
            Exception cause = exception is TargetInvocationException { InnerException: not null }
                ? exception.InnerException
                : exception;
            return $"<threw {cause.GetType().Name}: {cause.Message}>";
        }

        private static bool IsAlwaysText(object value)
        {
            // A SerializedProperty logs a Console error for every value property of another type than its own.
            return value is string or char or Enum or StringBuilder or Exception or MemberInfo or Delegate
                or UnityEngine.Object or SerializedProperty;
        }

        // The compiler also writes ToString, for anonymous types and records; that text repeats the members
        // and shows a nested list as its type name, so such a type is opened like any other.
        private static bool HasWrittenToString(object value)
        {
            Type type = value.GetType();
            if (value is ITuple or DictionaryEntry || IsKeyValuePair(type))
            {
                return false;
            }

            MethodInfo toString = type.GetMethod(nameof(ToString), Type.EmptyTypes);
            Type declaringType = toString.DeclaringType;
            return declaringType != typeof(object)
                && declaringType != typeof(ValueType)
                && !toString.IsDefined(typeof(CompilerGeneratedAttribute), false)
                && !declaringType.IsDefined(typeof(CompilerGeneratedAttribute), false);
        }

        private static bool IsKeyValuePair(Type type)
        {
            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);
        }

        private static bool SaysMoreThanTheType(string text, Type type)
        {
            return text.Length > 0 && text != type.ToString() && text != type.FullName && text != type.Name;
        }
    }
}
