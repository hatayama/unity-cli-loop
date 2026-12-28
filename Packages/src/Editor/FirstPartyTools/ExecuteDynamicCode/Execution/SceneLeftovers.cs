using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells what a failed command left behind in the open scenes, as far as the root objects show it.
    /// Looking deeper would cost time on every command, and most commands only read.
    /// </summary>
    internal sealed class SceneLeftovers : ISceneChangeWatch
    {
        private const int MaxNames = 3;

        private readonly List<(Scene Scene, GameObject[] Roots)> _before;

        private SceneLeftovers(List<(Scene Scene, GameObject[] Roots)> before)
        {
            _before = before;
        }

        internal static SceneLeftovers Begin()
        {
            List<(Scene Scene, GameObject[] Roots)> before = new();
            // Changes made in Play Mode go away when it stops.
            if (EditorApplication.isPlaying)
            {
                return new SceneLeftovers(before);
            }

            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (scene.isLoaded)
                {
                    before.Add((scene, scene.GetRootGameObjects()));
                }
            }

            return new SceneLeftovers(before);
        }

        public string End(CommandOutcome outcome)
        {
            if (outcome == CommandOutcome.Succeeded || EditorApplication.isPlaying)
            {
                return null;
            }

            GameObject[] added = _before
                .Where(entry => entry.Scene.isLoaded)
                .SelectMany(entry => entry.Scene.GetRootGameObjects().Except(entry.Roots))
                .ToArray();
            int destroyedCount = _before
                .Where(entry => entry.Scene.isLoaded)
                .Sum(entry => entry.Roots.Count(root => root == null));
            return added.Length == 0 && destroyedCount == 0 ? null : Describe(added, destroyedCount);
        }

        public void Dispose()
        {
        }

        private static string Describe(GameObject[] added, int destroyedCount)
        {
            List<string> facts = new();
            if (added.Length > 0)
            {
                string names = string.Join(", ", added.Take(MaxNames).Select(root => root.name));
                string more = added.Length > MaxNames ? $" and {added.Length - MaxNames} more" : string.Empty;
                facts.Add($"left {CountOf(added.Length, "new root object")} in the open scenes ({names}{more})");
            }

            if (destroyedCount > 0)
            {
                facts.Add($"destroyed {CountOf(destroyedCount, "root object")}");
            }

            return $"The failed run {string.Join(" and ", facts)}. "
                + "With --undoable, the open scenes go back when a run fails.";
        }

        private static string CountOf(int count, string noun)
        {
            return count == 1 ? $"1 {noun}" : $"{count} {noun}s";
        }
    }
}
