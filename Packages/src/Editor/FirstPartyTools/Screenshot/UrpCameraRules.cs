using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

#if ULOOP_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a capture of one camera has to know about the Universal Render Pipeline. While another pipeline draws the
    /// project, no rule applies.
    /// </summary>
    internal static class UrpCameraRules
    {
        /// <summary>
        /// Format the camera is drawn in when the game shows it in HDR, or null when it is not.
        /// Why a capture needs it: URP draws in the format of the camera's target texture, and an ordinary texture cuts off
        /// colors brighter than white, so bloom and everything drawn over such colors would look different than in the game.
        /// </summary>
        internal static RenderTextureFormat? FindHdrFormat(Camera camera)
        {
#if ULOOP_HAS_URP
            UniversalRenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null || !pipeline.supportsHDR || !camera.allowHDR)
            {
                return null;
            }

            RenderTextureFormat format = pipeline.hdrColorBufferPrecision == HDRColorBufferPrecision._64Bits
                ? RenderTextureFormat.ARGBHalf
                : RenderTextureFormat.RGB111110Float;
            return SystemInfo.SupportsRenderTextureFormat(format) ? format : RenderTextureFormat.DefaultHDR;
#else
            return null;
#endif
        }

        /// <summary>
        /// Number of samples per pixel the camera is drawn with when the game shows it, or null while another pipeline draws.
        /// Why not the quality settings: URP writes its number there only when it starts, so they hold another one after a
        /// game changed the setting of URP.
        /// </summary>
        internal static int? FindSampleCount(Camera camera)
        {
#if ULOOP_HAS_URP
            UniversalRenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null)
            {
                return null;
            }

            ScriptableRenderer renderer = FindRenderer(camera, pipeline);
            bool isSmoothed = camera.allowMSAA && renderer != null && renderer.supportedRenderingFeatures.msaa;
            // Why at least one: a script can set zero, which URP takes for no smoothing.
            return isSmoothed ? Mathf.Max(1, pipeline.msaaSampleCount) : 1;
#else
            return null;
#endif
        }

        /// <summary>
        /// True for a camera that is drawn only on top of the Base cameras that list it, never by itself.
        /// </summary>
        internal static bool IsOverlay(Camera camera)
        {
#if ULOOP_HAS_URP
            return GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset
                && camera.TryGetComponent(out UniversalAdditionalCameraData data)
                && data.renderType == CameraRenderType.Overlay;
#else
            return false;
#endif
        }

        /// <summary>
        /// The cameras whose picture contains what an Overlay camera draws.
        /// </summary>
        internal static Camera[] FindBaseCameras(Camera overlay, IEnumerable<Camera> cameras)
        {
#if ULOOP_HAS_URP
            return cameras
                .Where(camera => camera.TryGetComponent(out UniversalAdditionalCameraData data)
                    && data.renderType == CameraRenderType.Base
                    // Why ask first: reading the list of a renderer without one logs a warning.
                    && data.scriptableRenderer.SupportsCameraStackingType(CameraRenderType.Base)
                    && data.cameraStack.Contains(overlay))
                .ToArray();
#else
            return Array.Empty<Camera>();
#endif
        }

#if ULOOP_HAS_URP
        private static ScriptableRenderer FindRenderer(Camera camera, UniversalRenderPipelineAsset pipeline)
        {
            ScriptableRenderer ownRenderer = camera.TryGetComponent(out UniversalAdditionalCameraData data)
                ? data.scriptableRenderer
                : null;
#if UNITY_6000_0_OR_NEWER
            return ownRenderer ?? pipeline.scriptableRenderer;
#else
            // Before Unity 6, URP looks for the abilities of the renderer only on the camera's own component.
            return ownRenderer;
#endif
        }
#endif
    }
}
