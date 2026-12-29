using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Options for advanced GameObject search
    /// </summary>
    public class GameObjectSearchOptions
    {
        public string NamePattern { get; set; } = "";
        public SearchMode SearchMode { get; set; } = SearchMode.exact;
        public RequiredComponent[] RequiredComponents { get; set; } = new RequiredComponent[0];
        public string Tag { get; set; } = "";
        public int? Layer { get; set; } = null;
        public bool IncludeInactive { get; set; } = false;
        public int MaxCount { get; set; } = 100;

        // Root object of the prefab asset to search instead of the open scenes or prefab; null for those.
        public GameObject PrefabAssetRoot { get; set; }
    }
}
