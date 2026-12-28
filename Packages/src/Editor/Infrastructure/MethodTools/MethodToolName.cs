using System.Linq;
using System.Reflection;
using System.Text;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Gives a tool method the name it is called by on the command line.
    /// </summary>
    internal static class MethodToolName
    {
        internal static string Of(MethodInfo method)
        {
            return method.GetCustomAttribute<UnityCliLoopToolAttribute>()?.Name ?? FromMethodName(method.Name);
        }

        /// <summary>
        /// Spells a method name in kebab-case: PlaceEnemies becomes place-enemies, GetHTTPStatus get-http-status.
        /// </summary>
        internal static string FromMethodName(string methodName)
        {
            StringBuilder name = new();
            for (int i = 0; i < methodName.Length; i++)
            {
                bool isUnderscore = methodName[i] == '_';
                bool endsWithDash = name.Length == 0 || name[name.Length - 1] == '-';
                if ((isUnderscore || StartsWord(methodName, i)) && !endsWithDash)
                {
                    name.Append('-');
                }

                if (!isUnderscore)
                {
                    name.Append(char.ToLowerInvariant(methodName[i]));
                }
            }

            return name.ToString().TrimEnd('-');
        }

        /// <summary>
        /// Whether the name reaches the CLI as one command: no space or other character that a shell takes apart, and
        /// no leading dash, which would make an option of it.
        /// </summary>
        internal static bool CanBeTyped(string name)
        {
            return name.Length > 0
                && char.IsLetterOrDigit(name[0])
                && name.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.');
        }

        // Of several capitals in a row, only the last one starts a word, and only when a small letter follows.
        private static bool StartsWord(string name, int index)
        {
            if (index == 0 || !char.IsUpper(name[index]))
            {
                return false;
            }

            bool isBeforeSmallLetter = index + 1 < name.Length && char.IsLower(name[index + 1]);
            return !char.IsUpper(name[index - 1]) || isBeforeSmallLetter;
        }
    }
}
