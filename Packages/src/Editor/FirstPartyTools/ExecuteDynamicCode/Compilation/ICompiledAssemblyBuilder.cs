using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Defines the Compiled Assembly contract used by uLoop.
    /// </summary>
    public interface ICompiledAssemblyBuilder
    {
        Task<CompiledAssemblyBuildResult> BuildAsync(
            DynamicCompilationPlan plan,
            RoslynCompilerOptions compilerOptions,
            CancellationToken ct = default);
    }
}
