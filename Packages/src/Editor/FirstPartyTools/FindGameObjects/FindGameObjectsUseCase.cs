using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Responsible for temporal cohesion of GameObject search processing
    /// Processing sequence: 1. Search criteria validation, 2. GameObject search execution, 3. Result conversion and formatting
    /// Related classes: FindGameObjectsTool, GameObjectFinderService, ComponentSerializer
    /// </summary>
    public class FindGameObjectsUseCase
    {
        private readonly GameObjectFinderService _finderService;
        private readonly ComponentSerializer _componentSerializer;

        public FindGameObjectsUseCase(GameObjectFinderService finderService, ComponentSerializer componentSerializer)
        {
            _finderService = finderService ?? throw new System.ArgumentNullException(nameof(finderService));
            _componentSerializer = componentSerializer ?? throw new System.ArgumentNullException(nameof(componentSerializer));
        }
        /// <summary>
        /// Execute GameObject search processing
        /// </summary>
        /// <param name="parameters">Search parameters</param>
        /// <param name="ct">Cancellation control token</param>
        /// <returns>Search result</returns>
        public Task<FindGameObjectsResponse> ExecuteAsync(
            FindGameObjectsSchema parameters,
            CancellationToken ct)
        {
            // Handle Selected mode separately
            if (parameters.SearchMode == SearchMode.selected)
            {
                if (!string.IsNullOrEmpty(parameters.PrefabPath))
                {
                    return Task.FromResult(CreateErrorResponse(
                        "--search-mode selected cannot be combined with --prefab-path: the selection is not part of the prefab asset. "
                        + "Search the prefab with another --search-mode."));
                }

                return Task.FromResult(ExecuteSelectedMode(parameters, ct));
            }

            // 1. Search criteria validation (skip for Selected mode)
            if (string.IsNullOrEmpty(parameters.NamePattern) &&
                (parameters.RequiredComponents == null || parameters.RequiredComponents.Length == 0) &&
                string.IsNullOrEmpty(parameters.Tag) &&
                !parameters.Layer.HasValue)
            {
                return Task.FromResult(CreateErrorResponse(
                    "At least one search criterion must be provided: --name-pattern, --required-components, --tag, or --layer. "
                    + "To read the current selection, pass --search-mode selected."));
            }

            if (parameters.MaxCount < 1)
            {
                return Task.FromResult(CreateErrorResponse(
                    $"--max-count must be at least 1 (got {parameters.MaxCount})."));
            }

            string patternError = FindRegexPatternError(parameters);
            if (patternError != null)
            {
                return Task.FromResult(CreateErrorResponse(patternError));
            }

            // 2. GameObject search execution
            ct.ThrowIfCancellationRequested();

            GameObject prefabAssetRoot;
            try
            {
                prefabAssetRoot = string.IsNullOrEmpty(parameters.PrefabPath) ? null : PrefabAssetReader.Load(parameters.PrefabPath);
            }
            catch (UnityCliLoopToolParameterValidationException ex)
            {
                // This tool answers every search that did not run with an ErrorMessage.
                return Task.FromResult(CreateErrorResponse(ex.Message));
            }

            try
            {
                GameObjectSearchOptions options = new()                {
                    NamePattern = parameters.NamePattern,
                    SearchMode = parameters.SearchMode,
                    RequiredComponents = parameters.RequiredComponents,
                    Tag = parameters.Tag,
                    Layer = parameters.Layer,
                    IncludeInactive = parameters.IncludeInactive,
                    MaxCount = parameters.MaxCount,
                    PrefabAssetRoot = prefabAssetRoot
                };
                
                GameObjectSearchResult searchResult = _finderService.FindGameObjectsAdvanced(options);
            
                // 3. Result conversion and formatting
                ct.ThrowIfCancellationRequested();
                
                ConvertedResults converted = ConvertResults(searchResult.Matches, ct);

                FindGameObjectsResponse response = new()                {
                    PrefabPath = prefabAssetRoot == null ? null : parameters.PrefabPath,
                    Results = converted.Results,
                    TotalFound = converted.Results.Length,
                    HasMore = searchResult.HasMore,
                    ProcessingErrors = converted.Errors,
                    Message = AddMissingContent(
                        FindGameObjectsSearchMessage.Build(parameters, searchResult, converted.Results.Length),
                        prefabAssetRoot)
                };

                // Underlying services are synchronous; wrapping in Task.FromResult for API consistency.
                return Task.FromResult(response);
            }
            catch (System.OperationCanceledException)
            {
                // A cancel is what the user asked for, not a search that failed.
                throw;
            }
            catch (System.Exception ex)
            {
                // Log full exception details for debugging
                UnityEngine.Debug.LogError($"GameObject search failed: {ex}");
                VibeLogger.LogError(
                    "gameobject_search_failed", 
                    "GameObject search execution failed", 
                    new { searchParameters = parameters, error = ex.Message }
                );
                
                return Task.FromResult(CreateErrorResponse(
                    "Search execution failed. Please check the logs for details."));
            }
        }

        // A match inside a nested prefab that could not be loaded would otherwise look like an object that does not exist.
        private static string AddMissingContent(string message, GameObject prefabAssetRoot)
        {
            string missingContent = prefabAssetRoot == null ? null : PrefabAssetReader.DescribeMissingContent(prefabAssetRoot);
            if (missingContent == null)
            {
                return message;
            }

            return message == null ? missingContent : $"{message} {missingContent}";
        }

        // The only place that sets ErrorMessage, so a search that did not run can never be answered as a success.
        private static FindGameObjectsResponse CreateErrorResponse(string errorMessage)
        {
            return new FindGameObjectsResponse
            {
                Success = false,
                Results = new FindGameObjectResult[0],
                TotalFound = 0,
                ErrorMessage = errorMessage
            };
        }

        /// <summary>
        /// Returns why the name pattern is not a usable regular expression, or null when there is nothing to report.
        /// </summary>
        private static string FindRegexPatternError(FindGameObjectsSchema parameters)
        {
            if (parameters.SearchMode != SearchMode.regex || string.IsNullOrEmpty(parameters.NamePattern))
            {
                return null;
            }

            try
            {
                _ = new Regex(parameters.NamePattern);
                return null;
            }
            catch (System.ArgumentException ex)
            {
                // .NET offers no check that does not throw, and only the exception carries the parser's reason.
                return $"--name-pattern '{parameters.NamePattern}' is not a valid regular expression: {ex.Message} " +
                       "Fix the pattern, or pass --search-mode contains to search for it as plain text.";
            }
        }

        /// <summary>
        /// Execute Selected mode: get currently selected GameObjects in Unity Editor
        /// Single selection returns JSON directly, multiple selection exports to file
        /// </summary>
        private FindGameObjectsResponse ExecuteSelectedMode(
            FindGameObjectsSchema parameters,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            GameObjectDetails[] selectedObjects = _finderService.FindSelectedGameObjects(parameters.IncludeInactive);

            // No selection
            if (selectedObjects.Length == 0)
            {
                return new FindGameObjectsResponse
                {
                    Results = new FindGameObjectResult[0],
                    TotalFound = 0,
                    Message = _finderService.HasSelectedGameObjects()
                        ? "Every selected GameObject is inactive in the hierarchy. Pass --include-inactive to read them."
                        : "No GameObjects are currently selected in Unity Editor."
                };
            }

            ConvertedResults converted = ConvertResults(selectedObjects, ct);
            FindGameObjectResult[] resultArray = converted.Results;
            ProcessingError[] errorArray = converted.Errors;

            // Single selection: return JSON directly
            if (resultArray.Length == 1)
            {
                return new FindGameObjectsResponse
                {
                    Results = resultArray,
                    TotalFound = 1,
                    ProcessingErrors = errorArray
                };
            }

            // No successful results
            if (resultArray.Length == 0)
            {
                return new FindGameObjectsResponse
                {
                    Results = new FindGameObjectResult[0],
                    TotalFound = 0,
                    ProcessingErrors = errorArray,
                    Message = "All selected GameObjects failed to process."
                };
            }

            // Multiple selection: export to file
            string filePath = FindGameObjectsResultExporter.ExportResults(resultArray);

            return new FindGameObjectsResponse
            {
                ResultsFilePath = filePath,
                TotalFound = resultArray.Length,
                Message = $"Multiple objects selected ({resultArray.Length}). Results exported to file.",
                ProcessingErrors = errorArray
            };
        }

        /// <summary>
        /// Converts found GameObjects into results, collecting a ProcessingError for each object whose
        /// components cannot be read instead of dropping it without a trace.
        /// </summary>
        private ConvertedResults ConvertResults(GameObjectDetails[] foundObjects, CancellationToken ct)
        {
            List<FindGameObjectResult> results = new();
            List<ProcessingError> errors = new();

            foreach (GameObjectDetails details in foundObjects)
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    results.Add(new FindGameObjectResult
                    {
                        Name = details.Name,
                        Path = details.Path,
                        ActiveSelf = details.ActiveSelf,
                        ActiveInHierarchy = details.ActiveInHierarchy,
                        Tag = details.GameObject.tag,
                        Layer = details.GameObject.layer,
                        Components = _componentSerializer.SerializeComponents(details.GameObject)
                    });
                }
                catch (System.Exception ex)
                {
                    // One unreadable object must not fail the whole search; it is reported in ProcessingErrors.
                    UnityEngine.Debug.LogWarning($"Failed to process GameObject '{details.Name}': {ex.Message}");
                    VibeLogger.LogWarning(
                        "gameobject_processing_failed",
                        $"Failed to process GameObject: {details.Name}",
                        new { gameObjectName = details.Name, gameObjectPath = details.Path, error = ex.Message }
                    );
                    errors.Add(new ProcessingError
                    {
                        GameObjectName = details.Name,
                        GameObjectPath = details.Path,
                        Error = ex.Message
                    });
                }
            }

            return new ConvertedResults(results.ToArray(), errors.Count > 0 ? errors.ToArray() : null);
        }

        /// <summary>
        /// Results converted from found GameObjects, and the objects that could not be read (null when none).
        /// </summary>
        private sealed class ConvertedResults
        {
            public ConvertedResults(FindGameObjectResult[] results, ProcessingError[] errors)
            {
                Results = results;
                Errors = errors;
            }

            public FindGameObjectResult[] Results { get; }

            public ProcessingError[] Errors { get; }
        }
    }
}
