using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Coordinates retrieval, filtering, limiting, and response creation for the bundled get-logs tool.
    /// </summary>
    public class GetLogsUseCase
    {
        private const string PositionLostMessage =
            "The Console no longer holds the logs up to that position: it was cleared, entries were removed, or Unity " +
            "restarted. This answer covers all logs it holds now.";

        private readonly IUnityCliLoopConsoleLogService _consoleLogs;
        private readonly LogFilteringService _filteringService;

        public GetLogsUseCase(IUnityCliLoopConsoleLogService consoleLogs, LogFilteringService filteringService)
        {
            _consoleLogs = consoleLogs ?? throw new ArgumentNullException(nameof(consoleLogs));
            _filteringService = filteringService ?? throw new ArgumentNullException(nameof(filteringService));
        }

        public Task<GetLogsResponse> ExecuteAsync(GetLogsSchema parameters, CancellationToken ct)
        {
            if (parameters == null)
            {
                throw new ArgumentNullException(nameof(parameters));
            }

            ct.ThrowIfCancellationRequested();
            RefuseWrongValues(parameters);
            ConsoleLogPosition position = ReadPosition(parameters.After);

            UnityCliLoopConsoleLogReading reading = _consoleLogs.GetLogsAfter(
                position,
                parameters.LogType.ToString(),
                parameters.SearchText,
                parameters.UseRegex,
                parameters.SearchInStackTrace,
                parameters.MaxCount);
            ct.ThrowIfCancellationRequested();

            LogEntry[] logs = _filteringService.FilterAndLimitLogs(
                reading.LogEntries,
                parameters.MaxCount,
                parameters.IncludeStackTrace);
            ct.ThrowIfCancellationRequested();

            GetLogsResponse response = new(
                message: reading.IsPositionLost ? PositionLostMessage : null,
                totalCount: reading.TotalCount,
                displayedCount: logs.Sum(log => log.Count),
                next: reading.Next.ToString(),
                logType: parameters.LogType.ToString(),
                maxCount: parameters.MaxCount,
                searchText: parameters.SearchText,
                includeStackTrace: parameters.IncludeStackTrace,
                logs: logs);

            return Task.FromResult(response);
        }

        private static void RefuseWrongValues(GetLogsSchema parameters)
        {
            if (parameters.MaxCount < 1)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"--max-count must be 1 or greater, but was {parameters.MaxCount}.");
            }

            if (string.IsNullOrEmpty(parameters.SearchText))
            {
                RefuseSearchOptionsWithoutText(parameters);
                return;
            }

            if (parameters.UseRegex)
            {
                RefuseUnreadablePattern(parameters.SearchText);
            }
        }

        // Ignoring them would pass all logs off as the ones that match, for example when a script lost the text.
        private static void RefuseSearchOptionsWithoutText(GetLogsSchema parameters)
        {
            string[] given = new[]
            {
                parameters.UseRegex ? "--use-regex" : null,
                parameters.SearchInStackTrace ? "--search-in-stack-trace" : null
            }.Where(option => option != null).ToArray();
            if (given.Length == 0)
            {
                return;
            }

            string options = string.Join(" and ", given);
            throw new UnityCliLoopToolParameterValidationException(
                $"{options} cannot be used without --search-text, the text to search for. " +
                $"To read all logs, leave out {options}.");
        }

        private static void RefuseUnreadablePattern(string pattern)
        {
            try
            {
                // .NET has no way to check a pattern other than building it, and only the parser knows the reason.
                Regex _ = new(pattern);
            }
            catch (ArgumentException ex)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"--search-text is not a valid regular expression: {ex.Message} " +
                    "Correct the pattern, or leave out --use-regex to search for the text as it is.",
                    ex);
            }
        }

        private static ConsoleLogPosition ReadPosition(string after)
        {
            // Not the same for empty text: it comes from a script that lost the value, and reading all logs would pass old
            // ones off as new.
            if (after == null)
            {
                return null;
            }

            if (ConsoleLogPosition.TryParse(after, out ConsoleLogPosition position))
            {
                return position;
            }

            throw new UnityCliLoopToolParameterValidationException(
                $"--after must be the Next value of an earlier get-logs answer, but was '{after}'. " +
                "Leave out --after to read all logs and get a new one.");
        }
    }
}
