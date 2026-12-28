using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes the full test lists that --list-only responses point to, and keeps only the newest ones.
    /// </summary>
    internal sealed class RunTestsListFileStore
    {
        private const string FileTimestampFormat = "yyyyMMdd_HHmmss_fffffff";
        private const string FileExtension = ".json";

        internal string DirectoryPath { get; }

        internal RunTestsListFileStore(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Path.IsPathRooted(directory))
            {
                throw new ArgumentException("The list directory must be an absolute path.", nameof(directory));
            }

            DirectoryPath = directory;
        }

        /// <summary>
        /// Creates the store for the open project. Call on the main thread, because the project root is
        /// read from Application.dataPath.
        /// </summary>
        internal static RunTestsListFileStore CreateForProject()
        {
            return new RunTestsListFileStore(Path.Combine(
                UnityCliLoopPathResolver.GetProjectRoot(),
                UnityCliLoopConstants.OUTPUT_ROOT_DIR,
                UnityCliLoopConstants.TEST_LISTS_DIR));
        }

        /// <summary>
        /// Writes one JSON file with every test and returns its path. Throws when the file cannot be written.
        /// </summary>
        internal string Write(
            UnityCliLoopTestMode testMode,
            IReadOnlyList<RunTestsCategorySummary> categories,
            IReadOnlyList<RunTestsListedTest> tests)
        {
            Directory.CreateDirectory(DirectoryPath);
            string timestamp = DateTime.UtcNow.ToString(FileTimestampFormat, CultureInfo.InvariantCulture);
            string path = Path.Combine(DirectoryPath, $"{timestamp}_{Guid.NewGuid():N}{FileExtension}");
            File.WriteAllText(path, Format(testMode, categories, tests));
            OutputFileRetention.DeleteOldestBeyondLimit(DirectoryPath, "*" + FileExtension);
            return path;
        }

        // Why one test per line: a text search for a name or a category then returns whole entries.
        private static string Format(
            UnityCliLoopTestMode testMode,
            IReadOnlyList<RunTestsCategorySummary> categories,
            IReadOnlyList<RunTestsListedTest> tests)
        {
            IEnumerable<string> testLines = tests.Select(test => JsonConvert.SerializeObject(new TestEntry(test)));
            return "{\"TestMode\":" + JsonConvert.ToString(testMode.ToString())
                + ",\"TestCount\":" + JsonConvert.ToString(tests.Count)
                + ",\n\"Categories\":" + JsonConvert.SerializeObject(categories)
                + ",\n\"Tests\":[\n" + string.Join(",\n", testLines) + "\n]}\n";
        }

        /// <summary>
        /// One test in the file.
        /// </summary>
        private sealed class TestEntry
        {
            public string FullName { get; }
            public string Assembly { get; }
            public IReadOnlyList<string> Categories { get; }
            public bool Explicit { get; }
            public bool Ignored { get; }

            public TestEntry(RunTestsListedTest test)
            {
                FullName = test.FullName;
                Assembly = test.Assembly;
                Categories = test.Categories;
                Explicit = test.IsExplicit;
                Ignored = test.IsIgnored;
            }
        }
    }
}
