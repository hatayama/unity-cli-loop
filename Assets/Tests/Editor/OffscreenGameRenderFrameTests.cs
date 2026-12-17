using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies an offscreen render leaves the graphics device ready for the next Editor window paint. This project uses
    /// URP, where a render that leaves a frame open goes unnoticed, so the tests switch to the Built-in pipeline.
    /// </summary>
    public sealed class OffscreenGameRenderFrameTests
    {
        private const string OpenFrameMessage = "had not finished rendering";

        private readonly List<string> _openFrameErrors = new List<string>();
        private Object _graphicsSettings;
        private Object _qualitySettings;
        private RenderPipelineAsset _defaultPipeline;
        private RenderPipelineAsset _qualityPipeline;
        private bool _wereGraphicsSettingsDirty;
        private bool _wereQualitySettingsDirty;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("No camera renders without a graphics device.");
            }

            _graphicsSettings = Unsupported.GetSerializedAssetInterfaceSingleton("GraphicsSettings");
            _qualitySettings = Unsupported.GetSerializedAssetInterfaceSingleton("QualitySettings");
            _wereGraphicsSettingsDirty = EditorUtility.IsDirty(_graphicsSettings);
            _wereQualitySettingsDirty = EditorUtility.IsDirty(_qualitySettings);
            _defaultPipeline = GraphicsSettings.defaultRenderPipeline;
            _qualityPipeline = QualitySettings.renderPipeline;
            GraphicsSettings.defaultRenderPipeline = null;
            QualitySettings.renderPipeline = null;
            _openFrameErrors.Clear();
            UnityEngine.Application.logMessageReceived += RecordOpenFrameError;
        }

        [TearDown]
        public void TearDown()
        {
            if (_graphicsSettings == null)
            {
                return;
            }

            UnityEngine.Application.logMessageReceived -= RecordOpenFrameError;
            GraphicsSettings.defaultRenderPipeline = _defaultPipeline;
            QualitySettings.renderPipeline = _qualityPipeline;
            // Assigning a value marks the project settings dirty, and a later save would then rewrite the files.
            ClearDirtyUnless(_wereGraphicsSettingsDirty, _graphicsSettings);
            ClearDirtyUnless(_wereQualitySettingsDirty, _qualitySettings);
        }

        /// <summary>
        /// Verifies an Editor window paints without an error after offscreen renders on the Built-in pipeline, both when
        /// every render has a paint of its own, as screenshots do, and when the renders share one, as a recording does.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void EditorWindowPaintsWithoutErrorAfterOffscreenRender(bool shareOnePaint)
        {
            Assert.That(GraphicsSettings.currentRenderPipeline, Is.Null, "The test must run on the Built-in pipeline.");
            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            GameObject cameraObject = new GameObject("OffscreenRenderFrameProbeCamera", typeof(Camera));
            try
            {
                EditorWindowPopupBridge.ShowPopupWithoutFocus(window);
                EditorWindowPopupBridge.RepaintImmediately(window);
                _openFrameErrors.Clear();

                if (shareOnePaint)
                {
                    using (OffscreenViewPaint paint = new OffscreenViewPaint())
                    {
                        OffscreenGameRender.Release(OffscreenGameRender.RenderToTemporary(paint));
                        OffscreenGameRender.Release(OffscreenGameRender.RenderToTemporary(paint));
                        EditorWindowPopupBridge.RepaintImmediately(window);
                    }
                }
                else
                {
                    RenderInNewPaint();
                    RenderInNewPaint();
                }

                EditorWindowPopupBridge.RepaintImmediately(window);

                Assert.That(_openFrameErrors, Is.Empty);
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(cameraObject);
            }
        }

        private static void RenderInNewPaint()
        {
            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                OffscreenGameRender.Release(OffscreenGameRender.RenderToTemporary(paint));
            }
        }

        private static void ClearDirtyUnless(bool wasDirty, Object settings)
        {
            if (!wasDirty)
            {
                EditorUtility.ClearDirty(settings);
            }
        }

        private void RecordOpenFrameError(string message, string stackTrace, LogType type)
        {
            if (message.Contains(OpenFrameMessage))
            {
                _openFrameErrors.Add(message);
            }
        }
    }
}
