using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies PlayModeView RenderTexture field resolution used by GameViewBridge.
    /// </summary>
    public class GameViewBridgeTests
    {
        private class FakePlayModeView
        {
#pragma warning disable CS0414 // Field is assigned for reflection-based tests only.
            private object m_TargetTexture = "texture";
#pragma warning restore CS0414
        }

        private class FakeSimulatorWindow : FakePlayModeView
        {
        }

        [Test]
        public void ResolveTargetTextureField_WhenCalledOnDeclaringType_FindsPrivateBaseField()
        {
            // Verifies GetField on the PlayModeView declaring type finds m_TargetTexture.
            FieldInfo field = GameViewBridge.ResolveTargetTextureField(typeof(FakePlayModeView));

            Assert.That(field, Is.Not.Null);
            Assert.That(field.Name, Is.EqualTo("m_TargetTexture"));
            Assert.That(field.DeclaringType, Is.EqualTo(typeof(FakePlayModeView)));
        }

        [Test]
        public void ResolveTargetTextureField_WhenDerivedTypeGetFieldMissesPrivateBaseField_DeclaringTypeStillResolves()
        {
            // Verifies the reflection pitfall: derived-type GetField cannot see private base fields.
            FieldInfo fromDerived = typeof(FakeSimulatorWindow).GetField(
                "m_TargetTexture",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo fromDeclaring = GameViewBridge.ResolveTargetTextureField(typeof(FakePlayModeView));

            Assert.That(fromDerived, Is.Null);
            Assert.That(fromDeclaring, Is.Not.Null);

            FakeSimulatorWindow instance = new();
            object value = fromDeclaring.GetValue(instance);
            Assert.That(value, Is.EqualTo("texture"));
        }

        [Test]
        public void GetRenderTexture_WhenMembersResolved_DoesNotThrow()
        {
            // Verifies PlayModeView type/method/field resolution completes without throwing.
            Assert.DoesNotThrow(() => GameViewBridge.GetRenderTexture());
        }

        [Test]
        public void ShowTabIfCovered_WhenAnotherTabCoversTheWindow_ShowsItOnce()
        {
            // Verifies a covered tab is brought to the front of its dock area, and that a visible one is left alone.
            // A dock area without a container window, so the test also runs in a batch Editor and opens nothing on screen.
            Type dockAreaType = typeof(EditorWindow).Assembly.GetType("UnityEditor.DockArea");
            ScriptableObject dockArea = ScriptableObject.CreateInstance(dockAreaType);
            CoveredWindow covered = ScriptableObject.CreateInstance<CoveredWindow>();
            CoveringWindow covering = ScriptableObject.CreateInstance<CoveringWindow>();
            try
            {
                AddTab(dockArea, covered);
                AddTab(dockArea, covering);
                covering.ShowTab();
                Assert.That(covered.hasFocus, Is.False, "the test needs the second tab in front of the first");

                bool wasCovered = GameViewBridge.ShowTabIfCovered(covered);
                bool wasCoveredAgain = GameViewBridge.ShowTabIfCovered(covered);

                Assert.That(wasCovered, Is.True);
                Assert.That(covered.hasFocus, Is.True);
                Assert.That(wasCoveredAgain, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(covering);
                UnityEngine.Object.DestroyImmediate(covered);
                UnityEngine.Object.DestroyImmediate(dockArea);
            }
        }

        private static void AddTab(ScriptableObject dockArea, EditorWindow window)
        {
            MethodInfo addTab = dockArea.GetType().GetMethod(
                "AddTab",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(EditorWindow), typeof(bool) },
                null);
            addTab.Invoke(dockArea, new object[] { window, false });
        }

        private sealed class CoveredWindow : EditorWindow
        {
        }

        private sealed class CoveringWindow : EditorWindow
        {
        }
    }
}
