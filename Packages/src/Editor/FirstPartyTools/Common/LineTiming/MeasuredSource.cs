using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using Mono.Cecil.Cil;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Shows the statements of the running code in the source files as they are now.
    /// </summary>
    internal sealed class MeasuredSource
    {
        private readonly ScriptFiles _scripts;
        private readonly Dictionary<(Assembly, string), MeasuredSourceFile> _files =
            new Dictionary<(Assembly, string), MeasuredSourceFile>();

        internal MeasuredSource(ScriptFiles scripts)
        {
            _scripts = scripts;
        }

        /// <summary>
        /// Returns the file the code of a method was built from.
        /// </summary>
        internal MeasuredSourceFile GetFile(MeasuredMethod method, StatementStart statement)
        {
            Assembly assembly = method.Body.Module.Assembly;
            (Assembly, string) key = (assembly, statement.Document.Url);
            if (!_files.TryGetValue(key, out MeasuredSourceFile file))
            {
                file = MeasuredSourceFile.Open(assembly, statement.Document, _scripts);
                _files.Add(key, file);
            }

            return file;
        }

        /// <summary>
        /// Whether the source of a method says something else now than the code that runs.
        /// </summary>
        internal bool HasNewerSource(MeasuredMethod method)
        {
            return method.Statements
                .GroupBy(statement => GetFile(method, statement))
                .Any(statements => statements.Key.HasNewerText(
                    statements.Min(statement => statement.StartLine),
                    statements.Max(statement => statement.EndLine)));
        }
    }
}
