using System;

using io.github.hatayama.UnityCliLoop.Application;

namespace io.github.hatayama.UnityCliLoop.CompositionRoot
{
    /// <summary>
    /// Creates server instances and drops the bundled tools' state of the previous server before each one.
    /// Why before creation and not once the server is ready: a server answers requests as soon as it
    /// starts, so a later reset would take the tool runtime away from a command that is already using it.
    /// </summary>
    internal sealed class ToolResettingServerInstanceFactory : IUnityCliLoopServerInstanceFactory
    {
        private readonly IUnityCliLoopServerInstanceFactory _inner;
        private readonly Action _resetServerScopedTools;

        internal ToolResettingServerInstanceFactory(
            IUnityCliLoopServerInstanceFactory inner,
            Action resetServerScopedTools)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _resetServerScopedTools = resetServerScopedTools
                ?? throw new ArgumentNullException(nameof(resetServerScopedTools));
        }

        public IUnityCliLoopServerInstance Create()
        {
            _resetServerScopedTools();
            return _inner.Create();
        }
    }
}
