using System;
using NUnit.Framework;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests that every window of the package gets its layout and its style.
    /// </summary>
    public class EditorWindowLayoutTests
    {
        [Test]
        public void AddTo_ForEveryLayout_AddsItsElementsAndItsStyle()
        {
            // Tests that no window is left without a layout or a style that Unity can load.
            foreach (EditorWindowLayoutFile file in Enum.GetValues(typeof(EditorWindowLayoutFile)))
            {
                VisualElement root = new VisualElement();

                EditorWindowLayout.AddTo(root, file);

                Assert.That(root.childCount, Is.GreaterThan(0), file.ToString());
                Assert.That(root.styleSheets.count, Is.EqualTo(1), file.ToString());
            }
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
        public void AddStyleTo_WhenUnityHasNotImportedTheLayoutBesideTheStyle_NamesTheLayout()
        {
            // Tests that a style is not trusted alone: one that Unity could not read loads without its rules.
            VisualElement root = new VisualElement();

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => EditorWindowLayout.AddStyleTo(root, (EditorWindowLayoutFile)(-1)));

            Assert.That(exception.Message, Does.Contain("Editor/UI/-1.uxml"));
            Assert.That(root.styleSheets.count, Is.EqualTo(0));
        }
    }
}
