using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Makes the answer from what a tool method hands back: nothing, a value, or a task that gives either later.
    /// </summary>
    internal sealed class MethodToolReturn
    {
        private readonly Type _returnType;

        // Null for a method that does not return a task, and for a task without a value.
        private readonly PropertyInfo _taskValue;

        internal MethodToolReturn(MethodInfo method)
        {
            _returnType = method.ReturnType;
            _taskValue = IsTask ? _returnType.GetProperty(nameof(Task<object>.Result)) : null;
        }

        private bool IsTask => typeof(Task).IsAssignableFrom(_returnType);

        private bool HasValue => IsTask ? _taskValue != null : _returnType != typeof(void);

        internal async Task<MethodToolResponse> ReadAsync(object returned, CancellationToken ct)
        {
            object value = returned;
            if (IsTask)
            {
                Task task = (Task)returned
                    ?? throw new InvalidOperationException("The method returned null instead of a task.");
                await task.ConfigureAwait(false);
                value = _taskValue?.GetValue(task);
            }

            if (!HasValue)
            {
                return new MethodToolResponse(result: null, resultOmitted: null);
            }

            // A method that waited can end on any thread, and the conversion reads Unity objects.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            ConvertedValue converted = ValueJsonConverter.Convert(value);
            return new MethodToolResponse(converted.Json, converted.Omitted);
        }
    }
}
