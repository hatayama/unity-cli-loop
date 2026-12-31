using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests that every window of the package gets its layout and its style.
    /// </summary>
    public class EditorWindowLayoutTests
    {
        [TestCase("Settings", "configuration-foldout")]
        [TestCase("Server", "toggle-server-button")]
        [TestCase("Setup", "nodejs-warning")]
        [TestCase("Skills", "skills-setup-panel")]
        [TestCase("Recordings", "record-button")]
        public void AddTo_WhenGivenALayout_AddsTheElementsAndTheStyleOfThatLayout(string name, string elementName)
        {
            // Tests that each window gets its own layout, with an element it looks for, and its own style.
            VisualElement root = new VisualElement();

            EditorWindowLayout.AddTo(root, Enum.Parse<EditorWindowLayoutFile>(name));

            Assert.That(root.Q<VisualElement>(elementName), Is.Not.Null);
            Assert.That(root.styleSheets.count, Is.EqualTo(1));
            Assert.That(AssetDatabase.GetAssetPath(root.styleSheets[0]), Does.EndWith("/" + name + ".uss"));
        }

        [Test]
        public void AddPartTo_WhenGivenAnElementOfTheWindow_AddsTheLayoutThereAndTheStyleToTheRoot()
        {
            // Tests that a part goes into its place while its style reaches the whole window.
            VisualElement root = new VisualElement();
            VisualElement place = new VisualElement();
            root.Add(place);

            EditorWindowLayout.AddPartTo(root, place, EditorWindowLayoutFile.Skills);

            Assert.That(root.childCount, Is.EqualTo(1));
            Assert.That(place.childCount, Is.GreaterThan(0));
            Assert.That(root.styleSheets.count, Is.EqualTo(1));
            Assert.That(place.styleSheets.count, Is.EqualTo(0));
        }

        [Test]
        public void AddStyleTo_WhenGivenARoot_AddsNoElements()
        {
            // Tests that a window that builds its elements in code gets the style alone.
            VisualElement root = new VisualElement();

            EditorWindowLayout.AddStyleTo(root, EditorWindowLayoutFile.Setup);

            Assert.That(root.childCount, Is.EqualTo(0));
            Assert.That(root.styleSheets.count, Is.EqualTo(1));
        }

        [Test]
        public void AddTo_WhenUnityHasNotImportedTheFile_NamesTheFileAndLeavesTheWindowEmpty()
        {
            // Tests that a window that cannot get its layout says which file is missing.
            VisualElement root = new VisualElement();

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => EditorWindowLayout.AddTo(root, (EditorWindowLayoutFile)(-1)));

            Assert.That(exception.Message, Does.Contain("Editor/UI/-1.uxml"));
            Assert.That(root.childCount, Is.EqualTo(0));
        }

        [Test]
        public void AddStyleTo_WhenUnityHasNotImportedTheStyle_ReportsTheFileAndLeavesTheWindowUsable()
        {
            // Tests that a window that builds its elements in code goes on without a style.
            VisualElement root = new VisualElement();
            LogAssert.Expect(LogType.Error, new Regex("Editor/UI/-1\\.uss"));

            EditorWindowLayout.AddStyleTo(root, (EditorWindowLayoutFile)(-1));

            Assert.That(root.styleSheets.count, Is.EqualTo(0));
        }
    }
}
