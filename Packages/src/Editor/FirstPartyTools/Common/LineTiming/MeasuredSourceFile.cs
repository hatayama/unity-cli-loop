using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

using Mono.Cecil.Cil;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A source file in two versions: the one the running code was built from, and the one on disk.
    /// </summary>
    internal sealed class MeasuredSourceFile
    {
        private const int MaxCodeLength = 100;

        private readonly string[] _builtLines;
        private readonly EditedLineMap _map;

        /// <summary>The path from the project folder, for example <c>Assets/Spawner.cs</c>.</summary>
        internal string Path { get; }

        /// <param name="builtText">What the running code was built from, or null when nobody kept it.</param>
        /// <param name="currentText">What the file says now, or null when it is gone.</param>
        internal MeasuredSourceFile(string path, string builtText, string currentText)
        {
            Path = path;
            _builtLines = SourceLines.Split(builtText);
            _map = builtText == null || currentText == null ? null : EditedLineMap.BuildOrNull(builtText, currentText);
        }

        internal static MeasuredSourceFile Open(Assembly assembly, Document document, ScriptFiles scripts)
        {
            string assetPath = scripts.GetAssetPath(document.Url);
            string path = scripts.GetPathOnDisk(assetPath);
            byte[] current = scripts.ReadSource(path);
            string currentText = current == null ? null : Decode(current);
            string builtText = scripts.IsCompiled(assembly)
                ? GetCompiledText(assetPath, document, current, currentText, scripts.GetAssemblyPath(assembly))
                : GetReloadedText(assetPath, currentText);
            return new MeasuredSourceFile(path, builtText, currentText);
        }

        /// <summary>
        /// Returns the line in the file as it is now, or the line the code was built from when it is not in the file any more.
        /// </summary>
        internal int GetCurrentLine(int builtLine)
        {
            int currentLine = _map?.ToEditedLineOrZero(builtLine) ?? 0;
            return currentLine == 0 ? builtLine : currentLine;
        }

        /// <summary>
        /// Returns the code of a statement on one line, shortened when it is long. Empty when its text is not known.
        /// </summary>
        internal string GetCode(int startLine, int endLine)
        {
            string code = string.Join(
                " ",
                _builtLines.Skip(startLine - 1).Take(endLine - startLine + 1).Select(line => line.Trim()).Where(line => line.Length > 0));
            return code.Length <= MaxCodeLength ? code : code.Substring(0, MaxCodeLength) + "...";
        }

        /// <summary>
        /// Whether the file says something else now where the code of these lines came from. An unknown text counts as another one.
        /// </summary>
        internal bool HasNewerText(int startLine, int endLine)
        {
            if (_map == null)
            {
                return true;
            }

            bool isOldLineGone = Enumerable.Range(startLine, endLine - startLine + 1)
                .Any(line => _map.ToEditedLineOrZero(line) == 0 && !EditedLineMap.IsTrivialLine(_map.CompiledLineTextOrEmpty(line)));
            return isOldLineGone
                || _map.FirstUnmappedStatementLineOrZero(GetCurrentLine(startLine), GetCurrentLine(endLine)) != 0;
        }

        // A hot reload keeps no source text, but knows whether the file is still the one it read.
        private static string GetReloadedText(string assetPath, string currentText)
        {
            bool hasChanged = HotReloadPausePointCoordination.HotReloadSide?.HasShimSourceChangedOnDisk(assetPath) ?? true;
            return hasChanged ? null : currentText;
        }

        private static string GetCompiledText(
            string assetPath,
            Document document,
            byte[] current,
            string currentText,
            string assemblyPath)
        {
            return current != null && IsBuiltFrom(document, current)
                ? currentText
                : HotReloadPausePointCoordination.HotReloadSide?.GetVerifiedSnapshotSource(assetPath, assemblyPath);
        }

        private static bool IsBuiltFrom(Document document, byte[] content)
        {
            using HashAlgorithm algorithm = document.HashAlgorithm == DocumentHashAlgorithm.SHA256
                ? SHA256.Create()
                : (HashAlgorithm)SHA1.Create();
            return algorithm.ComputeHash(content).SequenceEqual(document.Hash);
        }

        private static string Decode(byte[] content)
        {
            using StreamReader reader = new StreamReader(new MemoryStream(content, false), Encoding.UTF8, true);
            return reader.ReadToEnd();
        }
    }
}
