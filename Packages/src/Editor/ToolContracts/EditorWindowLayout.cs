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
        /// <exception cref="InvalidOperationException">Unity has not imported one of the files.</exception>
        internal static void AddTo(VisualElement root, EditorWindowLayoutFile file)
        {
            AddPartTo(root, root, file);
        }

        /// <summary>
        /// Adds a layout below one element of a window, and its style to the root of that window.
        /// </summary>
        /// <exception cref="InvalidOperationException">Unity has not imported one of the files.</exception>
        internal static void AddPartTo(VisualElement root, VisualElement parent, EditorWindowLayoutFile file)
        {
            Debug.Assert(parent != null, "parent must not be null");

            // Why both are loaded first: a window must not keep a layout without its style.
            VisualTreeAsset layout = Load<VisualTreeAsset>(file, ".uxml");
            StyleSheet style = LoadStyle(file);
            layout.CloneTree(parent);
            root.styleSheets.Add(style);
        }

        /// <summary>
        /// Adds only the style of a layout to the root of a window that builds its elements in code.
        /// </summary>
        /// <exception cref="InvalidOperationException">Unity has not imported the file.</exception>
        internal static void AddStyleTo(VisualElement root, EditorWindowLayoutFile file)
        {
            Debug.Assert(root != null, "root must not be null");

            root.styleSheets.Add(LoadStyle(file));
        }

        private static StyleSheet LoadStyle(EditorWindowLayoutFile file)
        {
            // Why the layout is loaded too: a style whose path is too long loads as a style without rules and
            // reports nothing, while the layout beside it, whose path is one character longer, does not load.
            Load<VisualTreeAsset>(file, ".uxml");
            return Load<StyleSheet>(file, ".uss");
        }

        private static T Load<T>(EditorWindowLayoutFile file, string extension) where T : UnityEngine.Object
        {
            string path = $"{UnityCliLoopConstants.PackageAssetPath}/{FolderRelativePath}/{file}{extension}";
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                throw new InvalidOperationException(
                    $"Unity has not imported {path}. On Windows, Unity cannot import this file when its full " +
                    "path has 260 characters or more; move the project to a shorter path.");
            }

            return asset;
        }
    }
}
