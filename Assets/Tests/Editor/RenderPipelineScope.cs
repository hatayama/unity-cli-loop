using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Gives a test the render pipeline it asks for, null for the Built-in one, and afterwards the project its own settings
    /// back, the number of samples in the quality settings included.
    /// </summary>
    internal sealed class RenderPipelineScope : IDisposable
    {
        private readonly Object _graphicsSettings = Unsupported.GetSerializedAssetInterfaceSingleton("GraphicsSettings");
        private readonly Object _qualitySettings = Unsupported.GetSerializedAssetInterfaceSingleton("QualitySettings");
        private readonly RenderPipelineAsset _defaultPipeline = GraphicsSettings.defaultRenderPipeline;
        private readonly RenderPipelineAsset _qualityPipeline = QualitySettings.renderPipeline;
        private readonly int _antiAliasing = QualitySettings.antiAliasing;
        private readonly bool _wereGraphicsSettingsDirty;
        private readonly bool _wereQualitySettingsDirty;

        internal RenderPipelineScope(RenderPipelineAsset pipeline)
        {
            _wereGraphicsSettingsDirty = EditorUtility.IsDirty(_graphicsSettings);
            _wereQualitySettingsDirty = EditorUtility.IsDirty(_qualitySettings);
#if UNITY_6000_0_OR_NEWER
            if (pipeline == null && GraphicsSettings.currentRenderPipeline != null)
            {
                // URP asks the screen for its number of samples and never takes that back, and the Built-in pipeline would
                // use this number instead of the one in the quality settings.
                Screen.SetMSAASamples(0);
            }
#endif
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
        }

        public void Dispose()
        {
            GraphicsSettings.defaultRenderPipeline = _defaultPipeline;
            QualitySettings.renderPipeline = _qualityPipeline;
            QualitySettings.antiAliasing = _antiAliasing;
            // Assigning a value marks the project settings as changed, and a later save would then rewrite their files.
            ClearDirtyUnless(_wereGraphicsSettingsDirty, _graphicsSettings);
            ClearDirtyUnless(_wereQualitySettingsDirty, _qualitySettings);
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
