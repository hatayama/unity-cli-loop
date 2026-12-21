using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Checks a parsed --track spec against metadata only: finds the component type and turns each member
    /// into a field or an allowlisted engine property. Nothing is read from any object here, so a bad spec
    /// is refused before a recording starts.
    /// </summary>
    internal static class RecordingTrackMemberResolver
    {
        private const BindingFlags DeclaredMembers =
            BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static;

        internal static RecordingTrackBindingResult Resolve(RecordingTrackSpec spec, RecordingTrackTypeCatalog catalog)
        {
            string typeError = ResolveTargetType(spec, catalog, out Type targetType);
            if (typeError != null)
            {
                return RecordingTrackBindingResult.Failure(typeError);
            }

            List<MemberInfo> steps = new List<MemberInfo>(spec.Members.Count);
            Type current = targetType;
            for (int index = 0; index < spec.Members.Count; index++)
            {
                string name = spec.Members[index];
                string stepError = ResolveStep(current, name, out MemberInfo step, out Type valueType);
                if (stepError != null)
                {
                    return RecordingTrackBindingResult.Failure(stepError);
                }

                bool isLast = index == spec.Members.Count - 1;
                string shapeError = isLast
                    ? null
                    : CheckIntermediateType(name, valueType);
                if (shapeError != null)
                {
                    return RecordingTrackBindingResult.Failure(shapeError);
                }

                steps.Add(step);
                current = valueType;
            }

            if (!TryGetValueKind(current, out RecordingTrackValueKind kind))
            {
                return RecordingTrackBindingResult.Failure(DescribeUnsupportedTerminal(spec, current));
            }

            return RecordingTrackBindingResult.Success(new RecordingTrackBinding(spec, targetType, steps, kind));
        }

        private static string ResolveTargetType(RecordingTrackSpec spec, RecordingTrackTypeCatalog catalog, out Type type)
        {
            type = null;
            switch (spec.TypeKind)
            {
                case RecordingTrackTypeKind.GameObject:
                    type = typeof(GameObject);
                    return null;
                case RecordingTrackTypeKind.QualifiedName:
                    return ResolveQualifiedType(spec, catalog, out type);
                default:
                    return ResolveSimpleType(spec, catalog, out type);
            }
        }

        private static string ResolveSimpleType(RecordingTrackSpec spec, RecordingTrackTypeCatalog catalog, out Type type)
        {
            type = null;
            List<Type> matches = catalog.FindComponentsBySimpleName(spec.TypeName);
            if (matches.Count == 0)
            {
                return $"no component type named '{spec.TypeName}' is loaded.";
            }

            if (matches.Count > 1)
            {
                List<string> names = new List<string>(matches.Count);
                foreach (Type match in matches)
                {
                    names.Add($"[{match.FullName}, {match.Assembly.GetName().Name}]");
                }

                return $"'{spec.TypeName}' matches several component types: {string.Join(", ", names)}. "
                    + "Write one of them in brackets, passing --track as a JSON array because the name contains a comma.";
            }

            type = matches[0];
            return null;
        }

        private static string ResolveQualifiedType(RecordingTrackSpec spec, RecordingTrackTypeCatalog catalog, out Type type)
        {
            type = null;
            Assembly assembly = catalog.FindLoadedAssembly(spec.AssemblyName);
            if (assembly == null)
            {
                return $"assembly '{spec.AssemblyName}' is not loaded.";
            }

            Type found = assembly.GetType(spec.TypeName, false, false);
            if (found == null)
            {
                return $"assembly '{spec.AssemblyName}' has no type '{spec.TypeName}' (nested types use '+').";
            }

            if (!typeof(Component).IsAssignableFrom(found) || found.ContainsGenericParameters)
            {
                return $"'{spec.TypeName}' is not a non-generic Component type.";
            }

            type = found;
            return null;
        }

        // Most-derived declaration wins: a hiding member is never skipped in favour of its base namesake.
        private static string ResolveStep(Type owner, string name, out MemberInfo step, out Type valueType)
        {
            step = null;
            valueType = null;
            for (Type type = owner; type != null; type = type.BaseType)
            {
                MemberInfo[] members = type.GetMember(name, DeclaredMembers);
                if (members.Length == 0)
                {
                    continue;
                }

                return AcceptMember(owner, members[0], out step, out valueType);
            }

            return $"{owner.Name} has no field or property named '{name}'.";
        }

        private static string AcceptMember(Type owner, MemberInfo member, out MemberInfo step, out Type valueType)
        {
            step = null;
            valueType = null;
            if (member is FieldInfo field)
            {
                if (field.IsStatic)
                {
                    return $"'{field.Name}' is static; only instance fields are read.";
                }

                step = field;
                valueType = field.FieldType;
                return null;
            }

            if (member is PropertyInfo property)
            {
                return AcceptProperty(owner, property, out step, out valueType);
            }

            return $"'{member.Name}' on {owner.Name} is a {member.MemberType.ToString().ToLowerInvariant()}, not a field.";
        }

        private static string AcceptProperty(Type owner, PropertyInfo property, out MemberInfo step, out Type valueType)
        {
            step = null;
            valueType = null;
            if (property.GetIndexParameters().Length > 0)
            {
                return $"'{property.Name}' on {owner.Name} is an indexer; indexers are not read.";
            }

            if (!RecordingTrackPropertyAllowlist.Contains(property))
            {
                return $"'{property.Name}' on {owner.Name} is a property; only fields and these engine properties are read: "
                    + $"{RecordingTrackPropertyAllowlist.Describe()}. Read the field behind it instead.";
            }

            step = property;
            valueType = property.PropertyType;
            return null;
        }

        // A member reached through an object-, interface- or abstract-typed value would need the runtime type.
        private static string CheckIntermediateType(string name, Type valueType)
        {
            if (IsScalar(valueType))
            {
                return $"'{name}' is a {DescribeType(valueType)} value and has no members to read.";
            }

            if (valueType == typeof(object))
            {
                return $"'{name}' has type object; its members cannot be resolved before the recording starts.";
            }

            if (valueType.IsInterface)
            {
                return $"'{name}' has an interface type ({valueType.Name}); its members cannot be resolved before the recording starts.";
            }

            if (valueType.IsAbstract)
            {
                return $"'{name}' has an abstract type ({valueType.Name}); its members cannot be resolved before the recording starts.";
            }

            return null;
        }

        private static string DescribeUnsupportedTerminal(RecordingTrackSpec spec, Type type)
        {
            string last = spec.Members[spec.Members.Count - 1];
            if (type == typeof(decimal))
            {
                return $"'{last}' is a decimal; decimal values are not supported.";
            }

            return $"'{last}' has type {type.Name}; the last member must be an integer, float, double, bool, enum or string type"
                + " (for a vector pick a component such as '.y').";
        }

        private static bool IsScalar(Type type)
        {
            return TryGetValueKind(type, out RecordingTrackValueKind _) || type == typeof(decimal) || type == typeof(char);
        }

        private static string DescribeType(Type type)
        {
            if (type == typeof(float))
            {
                return "float";
            }

            if (type == typeof(double))
            {
                return "double";
            }

            if (type == typeof(bool))
            {
                return "bool";
            }

            if (type == typeof(string))
            {
                return "string";
            }

            return type.IsEnum ? "enum" : type.Name;
        }

        internal static bool TryGetValueKind(Type type, out RecordingTrackValueKind kind)
        {
            kind = RecordingTrackValueKind.Integer;
            if (type.IsEnum)
            {
                kind = RecordingTrackValueKind.Enum;
                return true;
            }

            switch (Type.GetTypeCode(type))
            {
                case TypeCode.SByte:
                case TypeCode.Byte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                case TypeCode.UInt64:
                    kind = RecordingTrackValueKind.Integer;
                    return true;
                case TypeCode.Single:
                case TypeCode.Double:
                    kind = RecordingTrackValueKind.Number;
                    return true;
                case TypeCode.Boolean:
                    kind = RecordingTrackValueKind.Bool;
                    return true;
                case TypeCode.String:
                    kind = RecordingTrackValueKind.String;
                    return true;
                default:
                    return false;
            }
        }
    }
}
