using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// A pipeline like one a project may write for itself: it draws one thing for every camera over what the texture holds,
    /// and it does not report the cameras it drew, which the pipelines of Unity do.
    /// </summary>
    internal sealed class UnreportingRenderPipelineAsset : RenderPipelineAsset
    {
        /// <summary>
        /// What every camera shows; nothing when it is null.
        /// </summary>
        internal Renderer Drawn { get; set; }

        protected override RenderPipeline CreatePipeline()
        {
            return new Pipeline(this);
        }

        private sealed class Pipeline : RenderPipeline
        {
            private readonly UnreportingRenderPipelineAsset _asset;

            internal Pipeline(UnreportingRenderPipelineAsset asset)
            {
                _asset = asset;
            }

#if UNITY_6000_1_OR_NEWER
            protected override void Render(ScriptableRenderContext context, List<Camera> cameras)
#else
            protected override void Render(ScriptableRenderContext context, Camera[] cameras)
#endif
            {
                foreach (Camera camera in cameras)
                {
                    context.SetupCameraProperties(camera);
                    using CommandBuffer commands = new();
                    commands.ClearRenderTarget(true, false, Color.clear);
                    if (_asset.Drawn != null)
                    {
                        commands.DrawRenderer(_asset.Drawn, _asset.Drawn.sharedMaterial);
                    }

                    context.ExecuteCommandBuffer(commands);
                    context.Submit();
                }
            }
        }
    }
}
