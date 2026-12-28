using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes a type the way C# source names it, from the namespace over the outer types to the type parameters. A type
    /// the compiler generated for a method gives the type that method belongs to.
    /// </summary>
    internal static class CSharpTypeName
    {
        internal static string Of(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            Type source = type;
            while (source.IsNested && source.Name.StartsWith("<", StringComparison.Ordinal))
            {
                source = source.DeclaringType;
            }

            Stack<Type> outerToInner = new Stack<Type>();
            for (Type current = source; current != null; current = current.DeclaringType)
            {
                outerToInner.Push(current);
            }

            // A nested type repeats the parameters of its outer types, so each level takes only its own share.
            Type[] parameters = source.GetGenericArguments();
            int used = 0;
            StringBuilder name = new StringBuilder(string.IsNullOrEmpty(source.Namespace) ? "" : source.Namespace + ".");
            string separator = "";
            foreach (Type level in outerToInner)
            {
                name.Append(separator).Append(NameWithoutArity(level));
                int own = level.GetGenericArguments().Length - used;
                if (own > 0)
                {
                    name.Append('<')
                        .Append(string.Join(", ", parameters.Skip(used).Take(own).Select(parameter => parameter.Name)))
                        .Append('>');
                }

                used += own;
                separator = ".";
            }

            return name.ToString();
        }

        private static string NameWithoutArity(Type type)
        {
            int arity = type.Name.IndexOf('`');
            return arity > 0 ? type.Name.Substring(0, arity) : type.Name;
        }
    }
}
