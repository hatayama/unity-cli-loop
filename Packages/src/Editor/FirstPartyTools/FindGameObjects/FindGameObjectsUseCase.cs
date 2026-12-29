using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using UnityEditor;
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
            // 1. Option validation
            string optionError = FindGameObjectsOptionCheck.FindError(parameters);
            if (optionError != null)
            {
                return Task.FromResult(CreateErrorResponse(optionError));
            }

            if (parameters.SearchMode == SearchMode.selected)
            {
                return Task.FromResult(ExecuteSelectedMode(parameters, ct));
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
                    RequiredComponents = RequiredComponent.FromNames(parameters.RequiredComponents),
                    Tag = parameters.Tag,
                    Layer = parameters.Layer,
                    IncludeInactive = parameters.IncludeInactive,
                    MaxCount = parameters.MaxCount,
                    PrefabAssetRoot = prefabAssetRoot
                };
                
                GameObjectSearchResult searchResult = _finderService.FindGameObjectsAdvanced(options);
                string unknownComponent = searchResult.Matches.Length == 0 ? DescribeUnknownComponent(options) : null;
                if (unknownComponent != null)
                {
                    return Task.FromResult(CreateErrorResponse(unknownComponent));
                }
            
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
            return prefabAssetRoot == null
                ? message
                : JoinMessages(message, PrefabAssetReader.DescribeMissingContent(prefabAssetRoot));
        }

        // Asked only when nothing matched, because Unity finds some components by names that no compiled type has.
        private static string DescribeUnknownComponent(GameObjectSearchOptions options)
        {
            return options.RequiredComponents
                .Select(component => component.DescribeUnknownName())
                .FirstOrDefault(description => description != null);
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
        /// Execute Selected mode: get currently selected GameObjects in Unity Editor
        /// Single selection returns JSON directly, multiple selection exports to file
        /// </summary>
        private FindGameObjectsResponse ExecuteSelectedMode(
            FindGameObjectsSchema parameters,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            SelectedGameObjects selected = _finderService.FindSelectedGameObjects(parameters.IncludeInactive);
            string leftOut = DescribeLeftOut(selected);

            if (selected.Found.Length == 0)
            {
                return new FindGameObjectsResponse
                {
                    Results = new FindGameObjectResult[0],
                    TotalFound = 0,
                    Message = leftOut ?? "No GameObjects are currently selected in Unity Editor."
                };
            }

            ConvertedResults converted = ConvertResults(selected.Found, ct);
            FindGameObjectResult[] resultArray = converted.Results;
            ProcessingError[] errorArray = converted.Errors;

            // Single selection: return JSON directly
            if (resultArray.Length == 1)
            {
                return new FindGameObjectsResponse
                {
                    Results = resultArray,
                    TotalFound = 1,
                    ProcessingErrors = errorArray,
                    Message = leftOut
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
                    Message = JoinMessages("No selected GameObject could be read. See ProcessingErrors.", leftOut)
                };
            }

            // Multiple selection: export to file
            string filePath = FindGameObjectsResultExporter.ExportResults(resultArray);

            return new FindGameObjectsResponse
            {
                ResultsFilePath = filePath,
                TotalFound = resultArray.Length,
                Message = JoinMessages($"{resultArray.Length} selected GameObjects exported to file.", leftOut),
                ProcessingErrors = errorArray
            };
        }

        // Without a word about them, the answer would look like the whole selection.
        private static string DescribeLeftOut(SelectedGameObjects selected)
        {
            if (selected.InactiveCount == 0)
            {
                return null;
            }

            int total = selected.Found.Length + selected.InactiveCount;
            return $"Left out as inactive in the hierarchy: {selected.InactiveCount} of {total} selected GameObjects. "
                + "Pass --include-inactive to read all of them.";
        }

        // Null stands for nothing to say, also in the answer.
        private static string JoinMessages(string first, string second)
        {
            return first == null || second == null ? first ?? second : $"{first} {second}";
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
                        Components = _componentSerializer.SerializeComponents(details.GameObject),
                        MissingScriptCount = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(details.GameObject)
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
