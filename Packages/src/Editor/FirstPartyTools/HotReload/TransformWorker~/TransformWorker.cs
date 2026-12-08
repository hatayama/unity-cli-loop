// Hot-reload transform worker: parse + semantic analysis of the edited C# files of one
// compilation assembly, emit static shim method sources (no Prefix wrappers) plus a per-method
// manifest / skip list.
// Runs out-of-process on the Unity-bundled .NET host against the Unity-bundled Roslyn.
// Generated shims mirror user method signatures verbatim; repo style rules apply to
// hand-written code only.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

public static class TransformWorkerProgram
{
    private const string RoslynDirectorySidecarFileName = "roslyn-directory.txt";

    // SyntaxAnnotation kind for original-source 1-based lines; survive rewriter + NormalizeWhitespace
    // so Emit can inject #line directives after formatting.
    internal const string UloopLineAnnotationKind = "uloop-line";

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        // Reason codes travel as their member name so the Editor reads them back by name and a
        // reordered enum never changes the wire.
        Converters = { new JsonStringEnumConverter() }
    };

    public static int Main(string[] args)
    {
        bool serve = args.Length == 1 && args[0] == TransformWorkerServeProtocol.ServeArgument;
        if (!serve && args.Length != 2)
        {
            Console.Error.WriteLine("usage: TransformWorker <input-json-path> <output-json-path> | --serve");
            return 2;
        }

        RegisterRoslynResolver();
        GlobalUsingSourceReader globalUsingSources = new GlobalUsingSourceReader();
        if (!serve)
        {
            return RunTransform(args[0], args[1], globalUsingSources);
        }

        // Resident mode: the host reads the response frames from stdout, so the loop redirects
        // Console.Out during each transform and writes frames to the original writer captured here.
        // Both ends declare UTF-8 so diagnostic text survives a non-UTF-8 default codepage on Windows.
        Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        TextWriter protocolOutput = Console.Out;
        return TransformWorkerServeLoop.Run(
            Console.In,
            protocolOutput,
            (inputJsonPath, outputJsonPath) => RunTransform(inputJsonPath, outputJsonPath, globalUsingSources),
            TransformWorkerServeProtocol.DefaultIdleTimeoutMilliseconds);
    }

    private static void RegisterRoslynResolver()
    {
        string roslynDirectoryPath = ReadRoslynDirectorySidecar();
        AssemblyLoadContext.Default.Resolving += (context, assemblyName) =>
        {
            string candidatePath = Path.Combine(roslynDirectoryPath, assemblyName.Name + ".dll");
            if (File.Exists(candidatePath))
            {
                return context.LoadFromAssemblyPath(candidatePath);
            }

            return null;
        };
    }

    private static string ReadRoslynDirectorySidecar()
    {
        string baseDirectory = AppContext.BaseDirectory;
        string sidecarPath = Path.Combine(baseDirectory, RoslynDirectorySidecarFileName);
        if (!File.Exists(sidecarPath))
        {
            throw new InvalidOperationException(
                "Roslyn directory sidecar not found next to worker.dll: " + sidecarPath);
        }

        string roslynDirectoryPath = File.ReadAllText(sidecarPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).Trim();
        if (string.IsNullOrEmpty(roslynDirectoryPath) || !Directory.Exists(roslynDirectoryPath))
        {
            throw new InvalidOperationException("Roslyn directory from sidecar is missing: " + roslynDirectoryPath);
        }

        return roslynDirectoryPath;
    }

    private static int RunTransform(
        string inputJsonPath,
        string outputJsonPath,
        GlobalUsingSourceReader globalUsingSources)
    {
        WorkerRequestTimings timings = new WorkerRequestTimings();
        WorkerInput input = ReadInput(inputJsonPath);
        timings.Lap("read_input");
        WorkerOutput invalidSources = TryCreateInvalidSourcesOutput(input);
        WorkerOutput output = invalidSources ?? WorkerGroupPipeline.Run(input, globalUsingSources, timings);
        timings.Lap("pipeline_remainder");
        output.Timings = timings.ToArray();
        WriteOutput(outputJsonPath, output);
        return 0;
    }

    // Why a run-level failure output (not a throw): the sources array crosses a process boundary
    // via JSON, so it is untrusted input rather than a broken internal contract. Both failures
    // below belong to no single source, which is what the run-level ParseErrors channel is for.
    private static WorkerOutput TryCreateInvalidSourcesOutput(WorkerInput input)
    {
        if (input.Sources.Length == 0)
        {
            return CreateRunFailureOutput("sources must contain at least one edited source.");
        }

        HashSet<string> projectRelativePaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (WorkerSourceInput source in input.Sources)
        {
            if (source == null)
            {
                return CreateRunFailureOutput("sources must not contain a null entry.");
            }

            if (!projectRelativePaths.Add(source.ProjectRelativePath ?? string.Empty))
            {
                return CreateRunFailureOutput(
                    "sources must not repeat a projectRelativePath within one run.");
            }
        }

        return null;
    }

    private static WorkerOutput CreateRunFailureOutput(string parseError)
    {
        return new WorkerOutput
        {
            ShimSource = string.Empty,
            Entries = Array.Empty<WorkerEntry>(),
            Skipped = Array.Empty<WorkerSkipped>(),
            Files = Array.Empty<WorkerFileOutput>(),
            ParseErrors = new[] { parseError }
        };
    }

    private static WorkerInput ReadInput(string inputJsonPath)
    {
        byte[] bytes = File.ReadAllBytes(inputJsonPath);
        WorkerInput input = JsonSerializer.Deserialize<WorkerInput>(bytes, JsonOptions);
        if (input == null)
        {
            throw new InvalidOperationException("Failed to deserialize worker input JSON.");
        }

        input.Sources ??= Array.Empty<WorkerSourceInput>();
        input.Defines ??= Array.Empty<string>();
        input.ReferencePaths ??= Array.Empty<string>();
        input.ExcludedMethodKeys ??= Array.Empty<string>();
        input.ExcludedAddedMethodKeys ??= Array.Empty<string>();
        input.AssemblySourcePaths ??= Array.Empty<string>();
        input.ChangedSiblingSourcePaths ??= Array.Empty<string>();
        input.ActiveMethodLabels ??= Array.Empty<string>();
        input.IntroducedTypeArtifacts ??= Array.Empty<WorkerIntroducedTypeArtifact>();
        foreach (WorkerIntroducedTypeArtifact artifact in input.IntroducedTypeArtifacts)
        {
            if (artifact != null)
            {
                artifact.Types ??= Array.Empty<WorkerIntroducedTypeArtifactType>();
            }
        }

        return input;
    }

    private static void WriteOutput(string outputJsonPath, WorkerOutput output)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(output, JsonOptions);
        File.WriteAllBytes(outputJsonPath, bytes);
    }

    internal static IEnumerable<TypeDeclarationSyntax> EnumerateTypeDeclarations(CompilationUnitSyntax root)
    {
        // Why interfaces: a new interface (including default methods) is absent from the compiled
        // assembly; enumerating it registers the type syntax key so the strip rewriter can drop
        // it instead of firing a false outside-body drift warning.
        return root.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .Where(static typeDeclaration =>
                typeDeclaration is ClassDeclarationSyntax
                || typeDeclaration is StructDeclarationSyntax
                || typeDeclaration is RecordDeclarationSyntax
                || typeDeclaration is InterfaceDeclarationSyntax);
    }
}
