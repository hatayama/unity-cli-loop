namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What tells one camera of the loaded scenes from the others.
    /// </summary>
    internal readonly struct SceneCameraEntry
    {
        public readonly string Name;

        /// <summary>
        /// Names from the scene root down to the camera, joined by slashes, without a leading one.
        /// </summary>
        public readonly string Path;

        public readonly string SceneName;

        /// <summary>
        /// True when the game does not draw this camera now: the component is disabled or its GameObject is inactive.
        /// </summary>
        public readonly bool IsOff;

        public SceneCameraEntry(string name, string path, string sceneName, bool isOff)
        {
            Name = name;
            Path = path;
            SceneName = sceneName;
            IsOff = isOff;
        }
    }
}
