using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Responsible for temporal cohesion of Unity Hierarchy retrieval processing
    /// Processing sequence: 1. Hierarchy information retrieval, 2. Data conversion, 3. Inline response or file output by size
    /// Related classes: GetHierarchyTool, HierarchyService, HierarchySerializer, HierarchyResultExporter
    /// </summary>
    public class GetHierarchyUseCase
    {
        // 16 KB stays well below the roughly 30,000 characters at which Claude Code truncates Bash
        // output and is about the size of two SKILL.md files. A larger hierarchy goes to a file so
        // the agent can read only the part it needs.
        public const int DEFAULT_INLINE_BYTE_LIMIT = 16 * 1024;

        private readonly HierarchyService _hierarchyService;
        private readonly HierarchySerializer _hierarchySerializer;
        private readonly int _inlineByteLimit;

        public GetHierarchyUseCase(HierarchyService hierarchyService, HierarchySerializer hierarchySerializer, int inlineByteLimit)
        {
            _hierarchyService = hierarchyService ?? throw new System.ArgumentNullException(nameof(hierarchyService));
            _hierarchySerializer = hierarchySerializer ?? throw new System.ArgumentNullException(nameof(hierarchySerializer));
            if (inlineByteLimit < 1)
            {
                throw new System.ArgumentOutOfRangeException(nameof(inlineByteLimit), inlineByteLimit, "The inline byte limit must be at least 1.");
            }

            _inlineByteLimit = inlineByteLimit;
        }
        /// <summary>
        /// Execute Unity Hierarchy retrieval processing
        /// </summary>
        /// <param name="parameters">Hierarchy retrieval parameters</param>
        /// <param name="ct">Cancellation control token</param>
        /// <returns>Hierarchy retrieval result</returns>
        public Task<GetHierarchyResponse> ExecuteAsync(GetHierarchySchema parameters, CancellationToken ct)
        {
            if (parameters == null)
            {
                throw new System.ArgumentNullException(nameof(parameters));
            }

            try
            {
                // 1. Hierarchy information retrieval
                HierarchyOptions options = new()                {
                    IncludeInactive = parameters.IncludeInactive,
                    MaxDepth = parameters.MaxDepth,
                    RootPath = parameters.RootPath,
                    IncludeComponents = parameters.IncludeComponents,
                    UseSelection = parameters.UseSelection,
                    PrefabAssetRoot = LoadPrefabAsset(parameters)
                };
                
                ct.ThrowIfCancellationRequested();
                
                List<HierarchyNode> nodes = _hierarchyService.GetHierarchyNodes(options);
                HierarchyContext context = _hierarchyService.GetContext(options);

                // 2. Data conversion to scene-grouped structure
                ct.ThrowIfCancellationRequested();
                HierarchySerializationOptions serOptions = new()                {
                    IncludePaths = parameters.IncludePaths,
                    UseComponentsLut = parameters.UseComponentsLut
                };
                HierarchySerializationResult result = _hierarchySerializer.BuildGroups(nodes, context, serOptions);

                if (parameters.UseSelection && !_hierarchyService.HasSelectedGameObjects())
                {
                    return Task.FromResult(GetHierarchyResponse.NothingSelected(result.Context));
                }

                string missingContent = DescribeMissingContent(options);

                // 3. Return a small hierarchy inline and save a large one to a file
                ct.ThrowIfCancellationRequested();
                // Measured with the response serializer settings so the counted shape is the shape that is sent.
                string inlineJson = JsonConvert.SerializeObject(
                    new { Context = result.Context, Hierarchy = result.Groups },
                    UnityCliLoopJsonResponseSerializerSettings.Settings);
                int inlineBytes = Encoding.UTF8.GetByteCount(inlineJson);
                if (inlineBytes <= _inlineByteLimit)
                {
                    return Task.FromResult(GetHierarchyResponse.Inline(result.Context, result.Groups, missingContent));
                }

                string filePath = HierarchyResultExporter.ExportHierarchyResults(result.Groups, result.Context);
                string message = "Hierarchy data saved below. Open the JSON to read 'Context' and 'Hierarchy'.";
                return Task.FromResult(GetHierarchyResponse.SavedToFile(filePath, missingContent == null ? message : $"{message} {missingContent}"));
            }
            catch (System.OperationCanceledException)
            {
                throw; // Re-throw cancellation exceptions
            }
            catch (UnityCliLoopToolParameterValidationException)
            {
                // Wrapped, a wrong parameter would reach the caller as an internal failure of the tool.
                throw;
            }
            catch (System.Exception ex)
            {
                // Log the error and re-throw
                VibeLogger.LogError("get_hierarchy_failed", $"Failed to get hierarchy: {ex.Message}", ex);
                throw new System.InvalidOperationException($"Failed to retrieve hierarchy: {ex.Message}", ex);
            }
        }

        // Says what the caller asked for but does not find in the answer, or returns null when nothing is missing.
        private string DescribeMissingContent(HierarchyOptions options)
        {
            string unreadable = options.PrefabAssetRoot == null
                ? null
                : PrefabAssetReader.DescribeMissingContent(options.PrefabAssetRoot);
            string inactive = _hierarchyService.DescribeInactiveRootsLeftOut(options);
            return unreadable == null || inactive == null ? unreadable ?? inactive : $"{unreadable} {inactive}";
        }

        /// <summary>
        /// Returns the prefab asset to read, or null when the request is about the open scenes or prefab.
        /// </summary>
        private static UnityEngine.GameObject LoadPrefabAsset(GetHierarchySchema parameters)
        {
            if (string.IsNullOrEmpty(parameters.PrefabPath))
            {
                return null;
            }

            if (parameters.UseSelection)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    "--use-selection cannot be combined with --prefab-path: the selection is not part of the prefab asset. "
                    + "Pass --root-path to start from an object inside the prefab.");
            }

            return PrefabAssetReader.Load(parameters.PrefabPath);
        }
    }
}
