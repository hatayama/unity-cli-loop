using System;

namespace io.github.hatayama.UnityCliLoop.Domain
{
    /// <summary>
    /// Names a type the way the project runner finds it in source code: by the outermost type it is written in,
    /// without type parameters.
    /// </summary>
    public static class SourceClassName
    {
        public static string Of(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            Type outermost = type;
            while (outermost.DeclaringType != null)
            {
                outermost = outermost.DeclaringType;
            }

            string name = outermost.Name.Split('`')[0];
            return string.IsNullOrEmpty(outermost.Namespace) ? name : outermost.Namespace + "." + name;
        }
    }
}
