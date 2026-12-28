using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// A tool written as one static method: the options are its parameters, and the answer is what it returns.
    /// </summary>
    internal sealed class MethodTool : IUnityCliLoopTool, IToolDeclaredByMember
    {
        private readonly MethodInfo _method;
        private readonly MethodToolParameters _parameters;
        private readonly MethodToolReturn _return;

        internal MethodTool(string toolName, MethodInfo method)
        {
            ToolName = toolName;
            _method = method;
            _parameters = new MethodToolParameters(toolName, method);
            _return = new MethodToolReturn(method);
        }

        public string ToolName { get; }

        public MemberInfo Declaration => _method;

        public ToolParameterSchema ParameterSchema => _parameters.Schema;

        public async Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
        {
            object[] arguments = _parameters.ReadArguments(paramsToken, ct);
            try
            {
                return await _return.ReadAsync(Invoke(arguments), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
            {
                // A cancelled call gets no answer, because its caller has gone; this caller still waits.
                throw new InvalidOperationException(
                    $"The method stopped as cancelled, but nobody cancelled the call: {exception.Message}",
                    exception);
            }
        }

        private object Invoke(object[] arguments)
        {
            try
            {
                return _method.Invoke(null, arguments);
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                // The author's own exception, with the place it was thrown from.
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }
    }
}
