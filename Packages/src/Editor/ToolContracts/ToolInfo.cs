using Newtonsoft.Json;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Catalog DTO returned by the CLI tool-details command.
    /// </summary>
    public class ToolInfo
    {
        [JsonProperty("name")] public string Name { get; }

        // Bundled tools have none here: the CLI takes their description from the skill.
        [JsonProperty("description", NullValueHandling = NullValueHandling.Ignore)] public string Description { get; }

        [JsonProperty("parameterSchema")] public ToolParameterSchema ParameterSchema { get; }

        [JsonProperty("displayDevelopmentOnly")] public bool DisplayDevelopmentOnly { get; }

        public ToolInfo(
            string name,
            ToolParameterSchema parameterSchema,
            bool displayDevelopmentOnly = false,
            string description = null)
        {
            Name = name;
            Description = description;
            ParameterSchema = parameterSchema;
            DisplayDevelopmentOnly = displayDevelopmentOnly;
        }
    }
}
