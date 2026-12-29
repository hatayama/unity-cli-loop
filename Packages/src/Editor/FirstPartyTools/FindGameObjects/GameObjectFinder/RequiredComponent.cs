using System;
using System.Collections.Generic;
using System.Linq;

using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One name given to --required-components, and the component types it stands for.
    /// </summary>
    public sealed class RequiredComponent
    {
        private static readonly char[] NameSeparators = { '.', '+', '/' };

        private readonly string _name;
        private readonly Type[] _types;

        private RequiredComponent(string name)
        {
            _name = name;
            // An answer shows both names of a component, so both must find it.
            _types = GetComponentTypes().Where(type => type.Name == name || type.FullName == name).ToArray();
        }

        public static RequiredComponent[] FromNames(string[] names)
        {
            return (names ?? new string[0])
                .Where(name => !string.IsNullOrEmpty(name))
                .Select(name => new RequiredComponent(name))
                .ToArray();
        }

        public bool IsOn(GameObject gameObject)
        {
            // Unity itself also knows names that no compiled component type has, for example IConstraint.
            return _types.Length == 0
                ? gameObject.GetComponent(_name) != null
                : _types.Any(type => gameObject.GetComponent(type) != null);
        }

        /// <summary>
        /// Says that no compiled component type has the name, and which types it may stand for instead. Null when one has it.
        /// </summary>
        public string DescribeUnknownName()
        {
            if (_types.Length > 0)
            {
                return null;
            }

            string lastName = _name.Substring(_name.LastIndexOfAny(NameSeparators) + 1);
            string[] similar = GetComponentTypes()
                .Where(type => string.Equals(type.Name, lastName, StringComparison.OrdinalIgnoreCase))
                .Select(type => type.FullName)
                .ToArray();
            string hint = similar.Length == 0 ? "" : $" Did you mean {string.Join(" or ", similar)}?";
            return $"--required-components '{_name}' is not a compiled component type of this project.{hint}";
        }

        private static IEnumerable<Type> GetComponentTypes()
        {
            // No object can have a component of an open generic type.
            return TypeCache.GetTypesDerivedFrom<Component>()
                .Append(typeof(Component))
                .Where(type => !type.ContainsGenericParameters);
        }
    }
}
