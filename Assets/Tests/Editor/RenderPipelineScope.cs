using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Gives a test the render pipeline it asks for, null for the Built-in one, and afterwards the project its own settings
    /// back, the numbers of samples in the quality settings and of the screen included.
    /// </summary>
    internal sealed class RenderPipelineScope : IDisposable
    {
        private readonly Object _graphicsSettings = Unsupported.GetSerializedAssetInterfaceSingleton("GraphicsSettings");
        private readonly Object _qualitySettings = Unsupported.GetSerializedAssetInterfaceSingleton("QualitySettings");
        private readonly RenderPipelineAsset _defaultPipeline = GraphicsSettings.defaultRenderPipeline;
        private readonly RenderPipelineAsset _qualityPipeline = QualitySettings.renderPipeline;
        private readonly int _antiAliasing = QualitySettings.antiAliasing;
#if UNITY_6000_0_OR_NEWER
        private readonly int _screenSamples = Screen.msaaSamples;
#else
        private readonly int _screenSamples = 0;
#endif
        private readonly bool _wereGraphicsSettingsDirty;
        private readonly bool _wereQualitySettingsDirty;

        internal RenderPipelineScope(RenderPipelineAsset pipeline)
        {
            _wereGraphicsSettingsDirty = EditorUtility.IsDirty(_graphicsSettings);
            _wereQualitySettingsDirty = EditorUtility.IsDirty(_qualitySettings);
            AskTheScreenForSamples(0);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
        }

        public void Dispose()
        {
            AskTheScreenForSamples(0);
            GraphicsSettings.defaultRenderPipeline = _defaultPipeline;
            QualitySettings.renderPipeline = _qualityPipeline;
            QualitySettings.antiAliasing = _antiAliasing;
            AskTheScreenForSamples(_screenSamples);
            // Assigning a value marks the project settings as changed, and a later save would then rewrite their files.
            ClearDirtyUnless(_wereGraphicsSettingsDirty, _graphicsSettings);
            ClearDirtyUnless(_wereQualitySettingsDirty, _qualitySettings);
        }

        // URP asks the screen for its number of samples when it starts and never takes that back, and the Built-in pipeline would
        // use this number instead of the one in the quality settings. Zero means that nobody asks. Unity 6 takes the call only
        // while a scriptable pipeline is in use, and before Unity 6 there is no such number.
        private static void AskTheScreenForSamples(int samples)
        {
#if UNITY_6000_0_OR_NEWER
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                Screen.SetMSAASamples(samples);
            }
#endif
        }

        private static void ClearDirtyUnless(bool wasDirty, Object settings)
        {
            if (!wasDirty)
            {
                EditorUtility.ClearDirty(settings);
            }
        }
    }
}
