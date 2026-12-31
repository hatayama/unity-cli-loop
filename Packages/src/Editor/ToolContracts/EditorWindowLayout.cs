using System;
using UnityEditor;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Puts the layouts and styles that come with the package into its windows.
    /// </summary>
    internal static class EditorWindowLayout
    {
        // Why one folder near the package root and not a folder beside each window: Unity on Windows cannot
        // import these files once their full path reaches 260 characters, and an installed package already
        // starts deep inside the project.
        private const string FolderRelativePath = "Editor/UI";

        /// <summary>
        /// Adds a layout and its style to the root of a window.
        /// </summary>
        /// <exception cref="InvalidOperationException">Unity has not imported the layout.</exception>
        internal static void AddTo(VisualElement root, EditorWindowLayoutFile file)
        {
            AddPartTo(root, root, file);
        }

        /// <summary>
        /// Adds a layout below one element of a window, and its style to the root of that window.
        /// </summary>
        /// <exception cref="InvalidOperationException">Unity has not imported the layout.</exception>
        internal static void AddPartTo(VisualElement root, VisualElement parent, EditorWindowLayoutFile file)
        {
            Debug.Assert(parent != null, "parent must not be null");

            string path = GetAssetPath(file, ".uxml");
            VisualTreeAsset layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            if (layout == null)
            {
                throw new InvalidOperationException(DescribeMissingFile(path));
            }

            layout.CloneTree(parent);
            AddStyleTo(root, file);
        }

        /// <summary>
        /// Adds only the style of a layout to the root of a window that builds its elements in code.
        /// </summary>
        internal static void AddStyleTo(VisualElement root, EditorWindowLayoutFile file)
        {
            Debug.Assert(root != null, "root must not be null");

            string path = GetAssetPath(file, ".uss");
            StyleSheet style = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
            if (style == null)
            {
                // Why no exception, as for a layout: without its style a window looks plain but still works.
                Debug.LogError(DescribeMissingFile(path));
                return;
            }

            root.styleSheets.Add(style);
        }

        private static string GetAssetPath(EditorWindowLayoutFile file, string extension)
        {
            return $"{UnityCliLoopConstants.PackageAssetPath}/{FolderRelativePath}/{file}{extension}";
        }

        private static string DescribeMissingFile(string path)
        {
            return $"Unity has not imported {path}. On Windows, Unity cannot import this file when its full " +
                "path has 260 characters or more; move the project to a shorter path.";
        }
    }
}
