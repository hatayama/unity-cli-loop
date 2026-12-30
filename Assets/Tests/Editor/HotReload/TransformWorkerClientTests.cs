using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json;

using NUnit.Framework;

using UnityEditor.Compilation;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for transform-worker bootstrap and skip/manifest smoke checks.
    /// </summary>
    public class TransformWorkerClientTests
    {
        /// <summary>
        /// A success-shaped worker payload with a missing file row is rejected instead of
        /// reaching downstream code that assumes one result per input source.
        /// </summary>
        [Test]
        public void InterpretOutputJson_MissingFileRow_ReturnsFailure()
        {
            TransformWorkerInputDto input = new TransformWorkerInputDto
            {
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/One.cs" },
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Two.cs" }
                }
            };

            // Goes through the same entry point the worker process path uses, so removing the
            // check from that path fails here instead of only failing a helper nothing calls.
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/One.cs\"}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("same count"));
        }

        /// <summary>
        /// Worker output rows must retain source order, so a reordered row is not accepted
        /// merely because the operation itself reported success.
        /// </summary>
        [Test]
        public void TryValidateOutput_ReorderedFileRows_ReturnsFailure()
        {
            TransformWorkerInputDto input = new TransformWorkerInputDto
            {
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/One.cs" },
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Two.cs" }
                }
            };
            TransformWorkerOutputDto output = new TransformWorkerOutputDto
            {
                files = new[]
                {
                    new TransformWorkerFileOutputDto { projectRelativePath = "Assets/Two.cs" },
                    new TransformWorkerFileOutputDto { projectRelativePath = "Assets/One.cs" }
                }
            };

            bool valid = CreateOutputInterpreter().TryValidateOutput(input, output, out string errorMessage);

            Assert.That(valid, Is.False);
            Assert.That(errorMessage, Does.Contain("source order"));
        }

        /// <summary>
        /// Verifies that a non-empty unknown operation is rejected at the worker/client boundary
        /// instead of silently running the legacy transform operation.
        /// </summary>
        [Test]
        public async Task RunWorker_UnknownOperation_ReturnsFailure()
        {
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveE2EFixturePath(),
                ResolveE2EFixtureProjectRelativePath(),
                operation: "unknownOperation");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("Unknown worker operation"));
        }

        /// <summary>
        /// What: the real worker reports how long each of its stages took: reading the input
        /// first, the rest of the pipeline last, and parsing, reference loading and compilation
        /// creation in that order between them, none negative.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_OnE2EFixture_ReturnsTheWorkerStepsInOrder()
        {
            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync();
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            TransformWorkerTimingStepDto[] timings = result.Output.timings;
            Assert.That(timings, Is.Not.Null, "timings");

            int readInput = Array.FindIndex(timings, step => step.step == "read_input");
            int parseSources = Array.FindIndex(timings, step => step.step == "parse_sources");
            int collectReferences = Array.FindIndex(timings, step => step.step == "collect_references");
            int createCompilation = Array.FindIndex(timings, step => step.step == "create_compilation");
            int pipelineRemainder = Array.FindIndex(timings, step => step.step == "pipeline_remainder");
            // Why each presence first: a missing stage is -1 and would pass an order comparison.
            Assert.That(readInput, Is.GreaterThanOrEqualTo(0), "read_input");
            Assert.That(parseSources, Is.GreaterThanOrEqualTo(0), "parse_sources");
            Assert.That(collectReferences, Is.GreaterThanOrEqualTo(0), "collect_references");
            Assert.That(createCompilation, Is.GreaterThanOrEqualTo(0), "create_compilation");
            Assert.That(pipelineRemainder, Is.GreaterThanOrEqualTo(0), "pipeline_remainder");
            Assert.That(readInput, Is.EqualTo(0), "read_input first");
            Assert.That(pipelineRemainder, Is.EqualTo(timings.Length - 1), "pipeline_remainder last");
            Assert.That(parseSources, Is.LessThan(collectReferences), "parse before references");
            Assert.That(collectReferences, Is.LessThan(createCompilation), "references before compilation");
            foreach (TransformWorkerTimingStepDto step in timings)
            {
                Assert.That(step.ms, Is.GreaterThanOrEqualTo(0), step.step);
            }
        }

        private const string TestAssemblyName = "UnityCLILoop.Tests.Editor.HotReload";
        private const int SelfSnapshotBatchSize = 16;
        private const string ExpectedListEnumeratorFullName =
            "System.Collections.Generic.List`1/Enumerator<System.Int32>";

        // Why: a method-less type is correctly reported as unchanged=0/skipped=0, so it
        // cannot satisfy the "at least one recognized method" invariant. The allow-list
        // waives only that count check; the worker still runs. A new method-less fixture
        // must be added here rather than skipped silently by a heuristic.
        private static readonly string[] SelfSnapshotMethodlessTypeAllowList =
        {
            "HotReloadSiblingConstDefinitions.cs",
            "HotReloadCrossFileAddedMemberHolder.cs",
            "HotReloadAddedUnityMessageE2EFixtures.cs",
            "HotReloadBindingSplitPayload.cs",
            "HotReloadSnapshotBodylessFixture.cs",
            "HotReloadSiblingEnumDefinitions.cs",
            "HotReloadInternalMonoBehaviourBase.cs",
            "HotReloadIntroducedTypeStageProbe.cs",
            "HotReloadInternalSignatureProbe.cs",
            "HotReloadGlobalUsingBehaviourBase.cs",
            "HotReloadGlobalUsingMode.cs",
            "IsExternalInit.cs",
        };

        /// <summary>
        /// What: bootstrap compiles (or reuses a cached) worker.dll, then running the worker on the
        /// e2e fixture source returns shim entries and the expected skip reasons — including bare
        /// sibling qualify, conditional-access skip, private delegate invoke (bare / this / other),
        /// null-coalescing assignment skip, and property-receiver compound-write skip.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_OnE2EFixture_ReturnsEntriesAndExpectedSkips()
        {
            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync();
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output, Is.Not.Null);
            Assert.That(result.Output.entries, Is.Not.Null);
            Assert.That(result.Output.entries.Length, Is.GreaterThan(0), "Expected at least one shim entry.");
            Assert.That(result.Output.shimSource, Is.Not.Null.And.Not.Empty);

            bool foundCompute = false;
            bool foundQueryPrivateTransplant = false;
            bool foundListEnumeratorFullName = false;
            bool foundCallsBareSiblings = false;
            bool foundAsyncPrivateAndBareSibling = false;
            bool foundAsyncInvokePrivateDelegate = false;
            bool foundAsyncInvokePrivateDelegateOnThis = false;
            bool foundAsyncInvokePrivateDelegateOnOther = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == nameof(HotReloadE2EFixture.ComputeWithPrivate))
                {
                    foundCompute = true;
                    Assert.That(entry.shimMethodName, Does.Contain("__shim"));
                    Assert.That(entry.shimTypeName, Does.Contain("UloopHotReloadShims"));
                    Assert.That(entry.patchKind, Is.EqualTo("transplant"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.QueryPrivate))
                {
                    foundQueryPrivateTransplant = true;
                    Assert.That(entry.patchKind, Is.EqualTo("transplant"));
                    Assert.That(result.Output.shimSource, Does.Contain("__BindAccessors"));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__F__secret("), "The query's private read must use the accessor.\n" + slice);
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.CallsBareSiblings))
                {
                    foundCallsBareSiblings = true;
                    Assert.That(entry.patchKind, Is.EqualTo("transplant"));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__uloopInstance.VisibleSibling()"));
                    Assert.That(slice, Does.Contain(".VisibleStaticSibling()"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.AsyncPrivateAndBareSibling))
                {
                    foundAsyncPrivateAndBareSibling = true;
                    Assert.That(entry.patchKind, Is.EqualTo(HotReloadConstants.PatchKindDelegation));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__uloopInstance.VisibleSibling()"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.AsyncInvokePrivateDelegate))
                {
                    foundAsyncInvokePrivateDelegate = true;
                    Assert.That(entry.patchKind, Is.EqualTo(HotReloadConstants.PatchKindDelegation));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__F__callback(__uloopInstance)()"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.AsyncInvokePrivateDelegateOnThis))
                {
                    foundAsyncInvokePrivateDelegateOnThis = true;
                    Assert.That(entry.patchKind, Is.EqualTo(HotReloadConstants.PatchKindDelegation));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__F__callback(__uloopInstance)()"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.AsyncInvokePrivateDelegateOnOther))
                {
                    foundAsyncInvokePrivateDelegateOnOther = true;
                    Assert.That(entry.patchKind, Is.EqualTo(HotReloadConstants.PatchKindDelegation));
                    string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                    Assert.That(slice, Does.Contain("__F__callback(other)()"));
                }

                if (entry.methodName == nameof(HotReloadE2EFixture.CountEnumerator)
                    && entry.parameterTypeFullNames != null
                    && entry.parameterTypeFullNames.Length == 1
                    && entry.parameterTypeFullNames[0] == ExpectedListEnumeratorFullName)
                {
                    foundListEnumeratorFullName = true;
                }
            }

            Assert.That(foundCompute, Is.True, "ComputeWithPrivate entry missing from worker output.");
            Assert.That(
                foundQueryPrivateTransplant,
                Is.True,
                "QueryPrivate must be a transplant entry with a query-scoped accessor, not a worker skip.");
            Assert.That(
                foundCallsBareSiblings,
                Is.True,
                "CallsBareSiblings must transplant with qualified bare sibling calls.");
            Assert.That(
                foundAsyncPrivateAndBareSibling,
                Is.True,
                "AsyncPrivateAndBareSibling must be a delegation entry.");
            Assert.That(
                foundAsyncInvokePrivateDelegate,
                Is.True,
                "AsyncInvokePrivateDelegate must be a delegation entry with FieldRef invoke.");
            Assert.That(
                foundAsyncInvokePrivateDelegateOnThis,
                Is.True,
                "AsyncInvokePrivateDelegateOnThis must be a delegation entry with FieldRef invoke.");
            Assert.That(
                foundAsyncInvokePrivateDelegateOnOther,
                Is.True,
                "AsyncInvokePrivateDelegateOnOther must be a delegation entry with FieldRef on other.");
            Assert.That(
                foundListEnumeratorFullName,
                Is.True,
                "CountEnumerator parameterTypeFullNames must use Cecil nested-generic FullName: "
                + ExpectedListEnumeratorFullName);

            Assert.That(result.Output.skipped, Is.Not.Null, "Expected a skipped list from the worker.");
            // Why an entry: a direct base call in a compiled method's own statements is patched
            // through a base-call stand-in; the same call inside a lambda stays skipped.
            TransformWorkerEntryDto callsBaseEntry = FindEntryNamed(result, nameof(HotReloadE2EFixture.CallsBase));
            Assert.That(callsBaseEntry, Is.Not.Null, "CallsBase must be an entry.");
            Assert.That(callsBaseEntry.patchKind, Is.EqualTo("transplant"));
            AssertHasSkip(result, nameof(HotReloadE2EFixture.CallsBaseInLambda), "Calls a base method from a lambda");
            // Why an entry named by the compiled metadata name: an explicit implementation the
            // compiled type already has is patched, and the Editor finds it by that name.
            TransformWorkerEntryDto explicitPingEntry =
                FindEntryNamed(result, typeof(IHotReloadE2EMarker).FullName + ".ExplicitPing");
            Assert.That(explicitPingEntry.shimMethodName, Does.StartWith("ExplicitPing__shim"));
            AssertHasSkip(result, nameof(HotReloadE2EFixture.AsyncReadPrivateIndexer), "private/internal");
            AssertHasSkip(result, nameof(HotReloadE2EFixture.AsyncConditionalPrivateField), "conditional access");
            AssertHasSkip(result, nameof(HotReloadE2EFixture.AsyncNullCoalesceAssignPrivateProperty), "null-coalescing");
            AssertHasSkip(
                result,
                nameof(HotReloadE2EFixture.AsyncCompoundWriteViaPropertyReceiver),
                "receiver with possible side effects would be evaluated twice");
        }

        /// <summary>
        /// What: every worker entry carries a 1-based original-source line range (start &gt;= 1,
        /// start &lt;= end) and those ranges do not overlap within the fixture file.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_OnE2EFixture_EveryEntryHasAValidOriginalSourceLineRange()
        {
            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync();
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Empty);

            int fixtureLineCount = File.ReadAllLines(ResolveE2EFixturePath()).Length;
            List<(int Start, int End, string MethodName)> ranges =
                new List<(int Start, int End, string MethodName)>();
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                Assert.That(
                    entry.sourceStartLine,
                    Is.GreaterThanOrEqualTo(1),
                    "Entry missing a 1-based original source start line: " + entry.methodName);
                Assert.That(
                    entry.sourceStartLine,
                    Is.LessThanOrEqualTo(entry.sourceEndLine),
                    "Entry source start line must not be after its end line: " + entry.methodName);
                Assert.That(
                    entry.sourceEndLine,
                    Is.LessThanOrEqualTo(fixtureLineCount),
                    "Entry source end line exceeds fixture file line count: " + entry.methodName);
                ranges.Add((entry.sourceStartLine, entry.sourceEndLine, entry.methodName));
            }

            ranges.Sort((left, right) => left.Start.CompareTo(right.Start));
            for (int index = 1; index < ranges.Count; index++)
            {
                Assert.That(
                    ranges[index].Start,
                    Is.GreaterThan(ranges[index - 1].End),
                    "Original source line ranges overlap between "
                    + ranges[index - 1].MethodName
                    + " and "
                    + ranges[index].MethodName);
            }
        }

        /// <summary>
        /// What: emitted shimSource contains #line directives that name the project-relative path
        /// before methods/statements and #line default after each shim method.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_OnE2EFixture_ShimSourceContainsLineDirectives()
        {
            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync();
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.shimSource, Is.Not.Null.And.Not.Empty);

            string expectedDirectivePrefix = "#line ";
            string expectedPathLiteral = "\"" + ResolveE2EFixtureProjectRelativePath() + "\"";
            Assert.That(result.Output.shimSource, Does.Contain(expectedDirectivePrefix));
            Assert.That(result.Output.shimSource, Does.Contain(expectedPathLiteral));
            Assert.That(result.Output.shimSource, Does.Contain("#line default"));

            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
                Assert.That(
                    slice,
                    Does.Contain(expectedDirectivePrefix),
                    "Shim method must carry at least one #line directive: " + entry.methodName);
                Assert.That(
                    slice,
                    Does.Contain(expectedPathLiteral),
                    "Shim method #line must name the project-relative path: " + entry.methodName);
                // Why outside SliceShimMethod: #line default is trailing trivia after the closing
                // '}', so the brace-bounded slice cannot see it — assert the reset in the gap
                // before the next method (or EOF) instead.
                Assert.That(
                    TextAfterShimMethodContainsLineDefault(
                        result.Output.shimSource,
                        entry.shimMethodName),
                    Is.True,
                    "Each shim method must be followed by #line default: " + entry.methodName);
            }
        }

        /// <summary>
        /// What: an expression-bodied method maps its #line to the arrow expression's original
        /// start line (not the declaration keyword line when they differ). Uses the compiled
        /// HotReloadAddedMemberHost.ArrowRead so the type is present in the test assembly.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_ArrowBodyMethod_LineDirectiveUsesArrowExpressionLine()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string hostPath = Path.Combine(
                Application.dataPath,
                "Tests",
                "Editor",
                "HotReload",
                "HotReloadAddedMemberHost.cs");
            string onDisk = File.ReadAllText(hostPath);
            string edited = onDisk.Replace(
                "        public int ArrowRead() => 1;",
                "        public int ArrowRead()\n            => 42;",
                StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk), "Precondition: ArrowRead must become multi-line.");

            string tempDirectory = Path.Combine(
                projectRoot,
                "Library",
                "UloopHotReload",
                "TestSources",
                "ArrowLineDirective");
            Directory.CreateDirectory(tempDirectory);
            string sourcePath = Path.Combine(tempDirectory, "ArrowBodyFixture.cs");
            File.WriteAllText(sourcePath, edited);

            string projectRelativePath = "Assets/Tests/Editor/HotReload/HotReloadAddedMemberHost.cs";
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                projectRelativePath,
                snapshotSource: onDisk);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Empty);

            TransformWorkerEntryDto arrowEntry = null;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == nameof(HotReloadAddedMemberHost.ArrowRead))
                {
                    arrowEntry = entry;
                    break;
                }
            }

            Assert.That(arrowEntry, Is.Not.Null, "ArrowRead entry missing.");
            // Why a separate arrow line: FindLineNumberContaining("=> 42;") must not match the
            // method-keyword line. Keep ArrowRead as `public int ArrowRead()\n            => 42;`
            // so the #line target stays the expression start, not the declaration.
            int expectedLine = FindLineNumberContaining(edited, "=> 42;");
            Assert.That(expectedLine, Is.GreaterThan(0));
            // Why not SliceShimMethod: expression-bodied shims have no `{` block to bound a slice.
            string expectedLineDirective = "#line " + expectedLine + " \"" + projectRelativePath + "\"";
            Assert.That(
                result.Output.shimSource,
                Does.Contain(expectedLineDirective),
                "Arrow-body #line must point at the expression start line.\n" + result.Output.shimSource);
            Assert.That(
                result.Output.shimSource,
                Does.Contain(arrowEntry.shimMethodName),
                "Shim method must appear in emitted source.");
        }

        /// <summary>
        /// What: extracts one shim method declaration from the aggregated shimSource so Contains
        /// asserts cannot pass via text belonging to a different entry.
        /// </summary>
        private static string SliceShimMethod(string shimSource, string shimMethodName)
        {
            Assert.That(shimMethodName, Is.Not.Null.And.Not.Empty);
            (bool found, int declarationStart, int closeBraceIndex) =
                FindShimMethodSpan(shimSource, shimMethodName);
            Assert.That(
                found,
                Is.True,
                "Could not locate a balanced shim method span for: " + shimMethodName);
            return shimSource.Substring(declarationStart, closeBraceIndex - declarationStart + 1);
        }

        /// <summary>
        /// What: returns whether <c>#line default</c> appears after a shim method's closing brace
        /// and before the next <c>public static</c> method declaration (or EOF).
        /// </summary>
        private static bool TextAfterShimMethodContainsLineDefault(string shimSource, string shimMethodName)
        {
            (bool found, int _, int closeBraceIndex) = FindShimMethodSpan(shimSource, shimMethodName);
            if (!found)
            {
                return false;
            }

            int gapStart = closeBraceIndex + 1;
            int nextMethod = shimSource.IndexOf("public static", gapStart, StringComparison.Ordinal);
            string gap = nextMethod < 0
                ? shimSource.Substring(gapStart)
                : shimSource.Substring(gapStart, nextMethod - gapStart);
            return gap.Contains("#line default", StringComparison.Ordinal);
        }

        /// <summary>
        /// What: finds a shim method's <c>public static</c> declaration start and the index of its
        /// end token (balanced <c>}</c>, or terminating <c>;</c> for expression-bodied shims) so
        /// slice and post-method gap checks share one scan.
        /// </summary>
        private static (bool Found, int DeclarationStart, int CloseBraceIndex) FindShimMethodSpan(
            string shimSource,
            string shimMethodName)
        {
            if (string.IsNullOrEmpty(shimSource) || string.IsNullOrEmpty(shimMethodName))
            {
                return (false, -1, -1);
            }

            // Why the '(': an added member's shim type also declares its invocation counter, whose
            // name starts with the shim method name.
            int nameIndex = shimSource.IndexOf(shimMethodName + "(", StringComparison.Ordinal);
            if (nameIndex < 0)
            {
                return (false, -1, -1);
            }

            int declarationStart = shimSource.LastIndexOf(
                "public static",
                nameIndex,
                StringComparison.Ordinal);
            if (declarationStart < 0)
            {
                return (false, -1, -1);
            }

            int arrowIndex = shimSource.IndexOf("=>", nameIndex, StringComparison.Ordinal);
            int openBrace = shimSource.IndexOf('{', nameIndex);
            // Why arrow-before-brace: expression-bodied shims have no '{'; IndexOf('{') would
            // otherwise latch onto the next method and falsely include its #line directives.
            if (arrowIndex >= 0 && (openBrace < 0 || arrowIndex < openBrace))
            {
                int semicolonIndex = FindExpressionBodiedShimSemicolon(shimSource, arrowIndex);
                if (semicolonIndex < 0)
                {
                    return (false, -1, -1);
                }

                return (true, declarationStart, semicolonIndex);
            }

            if (openBrace < 0)
            {
                return (false, -1, -1);
            }

            int depth = 0;
            for (int index = openBrace; index < shimSource.Length; index++)
            {
                char character = shimSource[index];
                if (character == '{')
                {
                    depth++;
                }
                else if (character == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return (true, declarationStart, index);
                    }
                }
            }

            return (false, -1, -1);
        }

        /// <summary>
        /// What: locates the terminating semicolon of an expression-bodied shim after its <c>=&gt;</c>.
        /// </summary>
        private static int FindExpressionBodiedShimSemicolon(string shimSource, int arrowIndex)
        {
            int parenDepth = 0;
            int bracketDepth = 0;
            int braceDepth = 0;
            for (int index = arrowIndex + 2; index < shimSource.Length; index++)
            {
                char character = shimSource[index];
                if (character == '(')
                {
                    parenDepth++;
                }
                else if (character == ')')
                {
                    parenDepth--;
                }
                else if (character == '[')
                {
                    bracketDepth++;
                }
                else if (character == ']')
                {
                    bracketDepth--;
                }
                else if (character == '{')
                {
                    braceDepth++;
                }
                else if (character == '}')
                {
                    braceDepth--;
                }
                else if (character == ';'
                    && parenDepth == 0
                    && bracketDepth == 0
                    && braceDepth == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private static void AssertHasSkip(
            TransformWorkerClientResult result,
            string methodNameFragment,
            string reasonFragment)
        {
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
            {
                if (skipped.method != null
                    && skipped.method.Contains(methodNameFragment)
                    && skipped.reason != null
                    && HotReloadWorkerReasonText.Render(skipped.reason)
                        .Contains(reasonFragment))
                {
                    return;
                }
            }

            Assert.Fail(
                "Expected skip for '" + methodNameFragment + "' with reason containing '"
                + reasonFragment + "'.");
        }

        /// <summary>
        /// What: a self-snapshot of every .cs file under Assets/Tests/Editor/HotReload/ yields
        /// Success, empty parseErrors/entries/declarationDriftWarnings, no duplicate-key baseline
        /// fallback, and at least one unchanged or skipped method (proves the worker recognized the
        /// file), except global-using-only files and the reviewed method-less allow-list. Permanent
        /// guard that identical source never false-patches after the unannotated-baseline fix.
        /// </summary>
        [Test]
        public async Task Run_WithSelfSnapshotOnHotReloadTestSources_TreatsAllMethodsUnchanged()
        {
            string directory = Path.Combine(
                Application.dataPath,
                "Tests",
                "Editor",
                "HotReload");
            Assert.That(Directory.Exists(directory), Is.True, "HotReload test directory missing.");
            string[] sourcePaths = Directory.GetFiles(directory, "*.cs", SearchOption.TopDirectoryOnly);
            Assert.That(sourcePaths.Length, Is.GreaterThan(0), "Expected at least one HotReload test .cs file.");

            // Why warm up first: EnsureWorkerAsync compiles into a shared cache directory on a
            // miss, and a first-time miss inside the measured loop would charge the first batch.
            TransformWorkerBootstrapResult bootstrap =
                await TransformWorkerBootstrap.EnsureWorkerAsync(
                    new TransformWorkerSourceHashCache(), CancellationToken.None);
            Assert.That(bootstrap.Success, Is.True, "Worker bootstrap failed: " + bootstrap.ErrorMessage);

            List<SelfSnapshotSource> sources = CollectSelfSnapshotSources(sourcePaths);

            // Why batch, and why sequentially: the worker input carries many sources at once as long
            // as they share one compiled assembly, which every HotReload test source does. The
            // resident worker host serializes requests, so only cutting the request count speeds the
            // run up; running the batches in order also keeps the failure report easy to read.
            List<string> failures = new List<string>();
            foreach (List<SelfSnapshotSource> batch in BuildSelfSnapshotBatches(sources))
            {
                TransformWorkerClientResult result = await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(
                    BuildInputForSelfSnapshotSources(batch),
                    CancellationToken.None);
                failures.AddRange(DescribeSelfSnapshotBatchFailures(batch, result));
            }

            Assert.That(
                failures,
                Is.Empty,
                "Self-snapshot must treat every HotReload test source as unchanged:\n"
                + string.Join("\n", failures));
        }

        /// <summary>
        /// Cuts the sources into batches of about SelfSnapshotBatchSize, keeping every file of one
        /// stem (Fixture.cs, Fixture.Other.cs) in the same batch. Why: an unchanged part of a partial
        /// type sent without its sibling reports declaration drift (a known false positive fixed
        /// separately), so a cut between the parts would make this test about that bug. Why order
        /// by stem first: Directory.GetFiles does not promise an order that keeps siblings adjacent.
        /// </summary>
        private static List<List<SelfSnapshotSource>> BuildSelfSnapshotBatches(List<SelfSnapshotSource> sources)
        {
            List<List<SelfSnapshotSource>> batches = new List<List<SelfSnapshotSource>>();
            List<SelfSnapshotSource> current = new List<SelfSnapshotSource>();
            string currentStem = null;
            List<SelfSnapshotSource> ordered = new List<SelfSnapshotSource>(sources);
            ordered.Sort((left, right) =>
            {
                int byStem = string.CompareOrdinal(SelfSnapshotStem(left), SelfSnapshotStem(right));
                return byStem != 0
                    ? byStem
                    : string.CompareOrdinal(Path.GetFileName(left.FullPath), Path.GetFileName(right.FullPath));
            });
            foreach (SelfSnapshotSource source in ordered)
            {
                string stem = SelfSnapshotStem(source);
                if (current.Count >= SelfSnapshotBatchSize && stem != currentStem)
                {
                    batches.Add(current);
                    current = new List<SelfSnapshotSource>();
                }

                current.Add(source);
                currentStem = stem;
            }

            if (current.Count > 0)
            {
                batches.Add(current);
            }

            return batches;
        }

        private static string SelfSnapshotStem(SelfSnapshotSource source)
        {
            string fileName = Path.GetFileName(source.FullPath);
            return fileName.Substring(0, fileName.IndexOf('.'));
        }

        /// <summary>
        /// Reads every candidate self-snapshot source in directory order, dropping the files that
        /// declare no type. Why drop them: a global-using-only file has no methods to mark
        /// unchanged, so the worker correctly emits empty entries/skipped/unchanged for it.
        /// </summary>
        private static List<SelfSnapshotSource> CollectSelfSnapshotSources(string[] sourcePaths)
        {
            List<SelfSnapshotSource> sources = new List<SelfSnapshotSource>(sourcePaths.Length);
            foreach (string sourcePath in sourcePaths)
            {
                string fullPath = Path.GetFullPath(sourcePath);
                string onDisk = File.ReadAllText(fullPath);
                if (!ContainsTypeDeclaration(onDisk))
                {
                    continue;
                }

                string fileName = Path.GetFileName(fullPath);
                sources.Add(new SelfSnapshotSource(
                    fullPath,
                    "Assets/Tests/Editor/HotReload/" + fileName,
                    onDisk,
                    IsSelfSnapshotMethodlessTypeAllowListed(fileName)));
            }

            return sources;
        }

        /// <summary>
        /// Turns one batch result into per-file failure lines ("path -> reason; reason") in source
        /// order. A failure that cannot be attributed to a single source fails every file in the
        /// batch, so a broken run is never reported as a clean one.
        /// </summary>
        private static List<string> DescribeSelfSnapshotBatchFailures(
            List<SelfSnapshotSource> batch,
            TransformWorkerClientResult result)
        {
            List<string> failures = new List<string>();
            string batchFailure = DescribeSelfSnapshotBatchLevelFailure(batch, result);
            if (batchFailure != null)
            {
                foreach (SelfSnapshotSource source in batch)
                {
                    failures.Add(source.ProjectRelativePath + " -> " + batchFailure);
                }

                return failures;
            }

            for (int index = 0; index < batch.Count; index++)
            {
                List<string> fileFailures =
                    DescribeSelfSnapshotFailures(batch[index], result.Output, index);
                if (fileFailures.Count == 0)
                {
                    continue;
                }

                failures.Add(batch[index].ProjectRelativePath + " -> " + string.Join("; ", fileFailures));
            }

            return failures;
        }

        /// <summary>
        /// Returns the reason a whole batch failed, or null when the result can be read per file.
        /// </summary>
        private static string DescribeSelfSnapshotBatchLevelFailure(
            List<SelfSnapshotSource> batch,
            TransformWorkerClientResult result)
        {
            if (!result.Success)
            {
                return "batch Success=false: " + result.ErrorMessage;
            }

            if (result.Output == null)
            {
                return "batch Output is null";
            }

            if (result.Output.parseErrors != null && result.Output.parseErrors.Length > 0)
            {
                return "batch parseErrors=[" + string.Join(" | ", result.Output.parseErrors) + "]";
            }

            // Why judge entries for the whole batch rather than per file: every source in the batch
            // is its own snapshot, so the run must emit no entry at all. Attributing entries by
            // sourceProjectRelativePath instead would let an entry carrying an unexpected path shape
            // belong to no file and slip past the "identical source never false-patches" guard.
            if (result.Output.entries != null && result.Output.entries.Length > 0)
            {
                return "batch entries=[" + FormatEntryMethodNames(result.Output.entries) + "]";
            }

            if (result.Output.files == null || result.Output.files.Length != batch.Count)
            {
                int fileCount = result.Output.files != null ? result.Output.files.Length : 0;
                return "batch files count mismatch (expected " + batch.Count + ", got " + fileCount + ")";
            }

            return null;
        }

        private static List<string> DescribeSelfSnapshotFailures(
            SelfSnapshotSource source,
            TransformWorkerOutputDto output,
            int fileIndex)
        {
            List<string> fileFailures = new List<string>();
            TransformWorkerFileOutputDto file = output.files[fileIndex];
            if (file.parseErrors != null && file.parseErrors.Length > 0)
            {
                fileFailures.Add("parseErrors=[" + string.Join(" | ", file.parseErrors) + "]");
            }

            int unchangedCount = CountUnchangedMethodsForSource(output.unchangedMethods, source);
            int skippedCount = CountSkippedForSource(output.skipped, source);
            if (!source.IsMethodlessTypeAllowListed && unchangedCount + skippedCount < 1)
            {
                fileFailures.Add(
                    "unchangedMethods+skipped < 1 (unchanged="
                    + unchangedCount + ", skipped=" + skippedCount + ")");
            }

            if (file.declarationDriftWarnings != null && file.declarationDriftWarnings.Length > 0)
            {
                fileFailures.Add(
                    "declarationDriftWarnings=["
                    + string.Join(" | ", file.declarationDriftWarnings) + "]");
            }

            // Why check this here: a duplicate syntax-method key silently disables the baseline and
            // turns the run into patch-all, which would make an "entries empty" pass meaningless.
            if (file.baselineDisabledByDuplicateKeys)
            {
                fileFailures.Add("baselineDisabledByDuplicateKeys=true");
            }

            return fileFailures;
        }

        private static int CountUnchangedMethodsForSource(
            TransformWorkerUnchangedMethodDto[] unchangedMethods,
            SelfSnapshotSource source)
        {
            if (unchangedMethods == null)
            {
                return 0;
            }

            int count = 0;
            foreach (TransformWorkerUnchangedMethodDto unchanged in unchangedMethods)
            {
                if (IsRowForSource(unchanged.sourceProjectRelativePath, source))
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountSkippedForSource(
            TransformWorkerSkippedDto[] skipped,
            SelfSnapshotSource source)
        {
            if (skipped == null)
            {
                return 0;
            }

            int count = 0;
            foreach (TransformWorkerSkippedDto skippedMethod in skipped)
            {
                if (IsRowForSource(skippedMethod.sourceProjectRelativePath, source))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsRowForSource(string sourceProjectRelativePath, SelfSnapshotSource source)
        {
            return string.Equals(
                sourceProjectRelativePath,
                source.ProjectRelativePath,
                StringComparison.Ordinal);
        }

        /// <summary>
        /// One HotReload test source checked against itself as its own snapshot.
        /// </summary>
        private sealed class SelfSnapshotSource
        {
            internal SelfSnapshotSource(
                string fullPath,
                string projectRelativePath,
                string onDiskText,
                bool isMethodlessTypeAllowListed)
            {
                FullPath = fullPath;
                ProjectRelativePath = projectRelativePath;
                OnDiskText = onDiskText;
                IsMethodlessTypeAllowListed = isMethodlessTypeAllowListed;
            }

            internal string FullPath { get; }
            internal string ProjectRelativePath { get; }
            internal string OnDiskText { get; }
            internal bool IsMethodlessTypeAllowListed { get; }
        }

        /// <summary>
        /// What: an identical self-snapshot of HotReloadShapeFixture treats every method as
        /// unchanged (empty entries; all five shape methods listed in unchangedMethods). Guards
        /// the annotated-vs-plain AreEquivalent asymmetry on long-return / unchecked / switch.
        /// </summary>
        [Test]
        public async Task Run_WithIdenticalSnapshotOnShapeFixture_TreatsAllMethodsUnchanged()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output, Is.Not.Null);
            Assert.That(
                result.Output.entries,
                Is.Empty,
                "Identical snapshot must emit no patch entries; got: "
                + FormatEntryMethodNames(result.Output.entries));

            string[] expectedMethods =
            {
                nameof(HotReloadShapeFixture.ShortSingle),
                nameof(HotReloadShapeFixture.ExpressionBodied),
                nameof(HotReloadShapeFixture.LongSingleReturn),
                nameof(HotReloadShapeFixture.UncheckedLongBody),
                nameof(HotReloadShapeFixture.SwitchMessage),
            };
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);
            HashSet<string> unchangedNames = new HashSet<string>();
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                unchangedNames.Add(unchanged.methodName);
            }

            Assert.That(
                unchangedNames,
                Is.SupersetOf(expectedMethods),
                "Identical snapshot must list all five shape methods in unchangedMethods; got: "
                + string.Join(", ", unchangedNames));
        }

        /// <summary>
        /// What: with a snapshot whose ComputeWithPrivate body differs, the worker emits only that
        /// edited method and lists the remaining methods in unchangedMethods.
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDifferingOnlyInOneMethod_EmitsOnlyEditedMethod()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string snapshotSource = onDisk.Replace(
                "return _secret + delta;",
                "return _secret + delta + 999;",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync(snapshotSource);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);
            Assert.That(result.Output.unchangedMethods.Length, Is.GreaterThan(0));
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "Method-body-only edits must not emit the outside-method-body drift warning.");

            bool foundCompute = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                Assert.That(
                    entry.methodName,
                    Is.Not.EqualTo(nameof(HotReloadE2EFixture.QueryPrivate)),
                    "Unedited QueryPrivate must not appear in entries.");
                if (entry.methodName == nameof(HotReloadE2EFixture.ComputeWithPrivate))
                {
                    foundCompute = true;
                }
            }

            Assert.That(foundCompute, Is.True, "Edited ComputeWithPrivate must appear in entries.");

            if (result.Output.skipped != null)
            {
                foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
                {
                    Assert.That(
                        skipped.method,
                        Does.Not.Contain(nameof(HotReloadE2EFixture.QueryPrivate)),
                        "Unedited QueryPrivate must not appear in skipped.");
                }
            }
        }

        /// <summary>
        /// What: every entry, skipped and unchangedMethod row the worker returns carries the
        /// projectRelativePath of the file the run was given.
        /// </summary>
        [Test]
        public async Task Run_OnE2EFixture_StampsEveryRowWithTheSourceProjectRelativePath()
        {
            string expectedPath = ResolveE2EFixtureProjectRelativePath();

            // Why two runs: a baseline-less run is the only one that produces skipped rows, and a
            // run against a partly matching snapshot is the only one that produces unchanged rows.
            // The snapshot below need not isolate a single method — any edit that leaves some
            // methods matching gives this test both entries and unchanged rows.
            TransformWorkerClientResult withoutSnapshot = await RunWorkerOnE2EFixtureAsync();
            Assert.That(withoutSnapshot.Success, Is.True, withoutSnapshot.ErrorMessage);
            Assert.That(withoutSnapshot.Output.entries, Is.Not.Empty);
            Assert.That(withoutSnapshot.Output.skipped, Is.Not.Empty);
            AssertRowsCarrySourcePath(withoutSnapshot, expectedPath);

            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string snapshotSource = onDisk.Replace(
                "return _secret + delta;",
                "return _secret + delta + 999;",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            TransformWorkerClientResult withSnapshot = await RunWorkerOnE2EFixtureAsync(snapshotSource);
            Assert.That(withSnapshot.Success, Is.True, withSnapshot.ErrorMessage);
            Assert.That(withSnapshot.Output.entries, Is.Not.Empty);
            Assert.That(withSnapshot.Output.unchangedMethods, Is.Not.Empty);
            AssertRowsCarrySourcePath(withSnapshot, expectedPath);
        }

        /// <summary>
        /// What: asserts every worker row of a result names <paramref name="expectedPath"/> as its source file.
        /// </summary>
        private static void AssertRowsCarrySourcePath(TransformWorkerClientResult result, string expectedPath)
        {
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                Assert.That(
                    entry.sourceProjectRelativePath,
                    Is.EqualTo(expectedPath),
                    "entry " + entry.methodName + " must name the edited file.");
            }

            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
            {
                Assert.That(
                    skipped.sourceProjectRelativePath,
                    Is.EqualTo(expectedPath),
                    "skipped " + skipped.method + " must name the edited file.");
            }

            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                Assert.That(
                    unchanged.sourceProjectRelativePath,
                    Is.EqualTo(expectedPath),
                    "unchangedMethod " + unchanged.methodName + " must name the edited file.");
            }
        }

        /// <summary>
        /// What: a snapshot that differs only by EOL (LF↔CRLF) treats every method as unchanged —
        /// Windows guardrail for line-ending noise — and lists ComputeWithPrivate in
        /// unchangedMethods.
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDifferingOnlyByEol_TreatsAllMethodsUnchanged()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string normalizedLf = onDisk.Replace("\r\n", "\n", StringComparison.Ordinal);
            // Opposite EOL of the on-disk bytes so the precondition holds for both LF and CRLF checkouts.
            string snapshotSource = onDisk.Contains("\r\n", StringComparison.Ordinal)
                ? normalizedLf
                : normalizedLf.Replace("\n", "\r\n", StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: EOL-swapped snapshot must differ as raw text.");

            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync(snapshotSource);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Empty);
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);
            Assert.That(result.Output.unchangedMethods.Length, Is.GreaterThan(0));
            bool foundComputeUnchanged = false;
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                if (unchanged.methodName == nameof(HotReloadE2EFixture.ComputeWithPrivate))
                {
                    foundComputeUnchanged = true;
                    break;
                }
            }

            Assert.That(
                foundComputeUnchanged,
                Is.True,
                "EOL-only snapshot must list ComputeWithPrivate in unchangedMethods.");
            Assert.That(result.Output.skipped, Is.Empty);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: a snapshot that changes only a field initializer emits the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotFieldInitializerChanged_EmitsOutsideMethodBodyWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string snapshotSource = onDisk.Replace(
                "private int _secret = 10;",
                "private int _secret = 11;",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk));

            TransformWorkerClientResult result = await RunWorkerOnE2EFixtureAsync(snapshotSource);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.Some.Contain("Edits outside method bodies in HotReloadE2EFixtures.cs"));
        }

        /// <summary>
        /// What: adding only an XML documentation comment above an existing method emits neither
        /// the file-level nor a named outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithXmlDocCommentOnlyEditOnAMethod_DoesNotEmitOutsideMethodBodyWarning()
        {
            const string fileName = "XmlDocCommentOnMethodDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => ReplaceUniqueFragment(
                    editedSource,
                    "        public int VisibleSibling()",
                    "        /// <summary>Documentation added by the test.</summary>\n        public int VisibleSibling()"));

            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: adding only a block comment inside a field initializer emits neither the
        /// file-level nor a named outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithBlockCommentOnlyEditInsideAFieldInitializer_DoesNotEmitOutsideMethodBodyWarning()
        {
            const string fileName = "BlockCommentInFieldInitializerDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => ReplaceUniqueFragment(
                    editedSource,
                    "private int _secret = 10;",
                    "private int _secret = /* comment added by the test */ 10;"));

            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: adding only a line comment on its own line above a field emits neither the
        /// file-level nor a named outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithLineCommentOnlyEditAboveAField_DoesNotEmitOutsideMethodBodyWarning()
        {
            const string fileName = "LineCommentAboveFieldDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => ReplaceUniqueFragment(
                    editedSource,
                    "        private int _secret = 10;",
                    "        // comment added by the test\n        private int _secret = 10;"));

            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: adding only a block comment between a field's type and its name emits neither the
        /// file-level nor a named outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithBlockCommentOnlyEditAfterAFieldType_DoesNotEmitOutsideMethodBodyWarning()
        {
            const string fileName = "BlockCommentAfterFieldTypeDrift.cs";
            // Why after the type: a comment on the same line belongs to the token before it, so
            // this one becomes part of the field's type rather than of its modifiers.
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => ReplaceUniqueFragment(
                    editedSource,
                    "private int _secret = 10;",
                    "private int /* comment added by the test */ _secret = 10;"));

            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: rewording only the XML documentation comment of the type emits neither the
        /// file-level nor a named outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithXmlDocCommentOnlyEditOnTheType_DoesNotEmitOutsideMethodBodyWarning()
        {
            const string fileName = "XmlDocCommentOnTypeDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => ReplaceUniqueFragment(
                    editedSource,
                    "Compiled fixture whose on-disk source path",
                    "Prebuilt fixture whose on-disk source path"));

            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Empty);
        }

        /// <summary>
        /// What: editing only a const value emits the dedicated const-drift warning and does not
        /// also emit the generic outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithConstValueOnlyEdit_EmitsConstDriftWithoutOutsideBodyWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk.Replace(
                "private const int TuningConst = 3;",
                "private const int TuningConst = 4;",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: const value must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, "ConstOnlyDriftWarning.cs");
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.Some.Contain("TuningConst").And.Contain("is 4 in the edited source but 3"),
                "Const-only edits must keep the dedicated const-drift warning.\n"
                + string.Join("\n", result.Output.files[0].declarationDriftWarnings));
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "Const-only edits must not also emit the generic outside-body warning.");
        }

        /// <summary>
        /// What: a changed sibling const is reported when the worker runs against the referencing
        /// file and ChangedSiblingSourcePaths points at the drifted holder.
        /// </summary>
        [Test]
        public async Task Run_WithChangedSiblingConstHolder_EmitsSiblingConstDriftWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string siblingPath = Path.Combine(directory, "SiblingConstHolderDrift.cs");
            File.WriteAllText(
                siblingPath,
                "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n"
                + "{\n"
                + "    public static class HotReloadSiblingConstDefinitions\n"
                + "    {\n"
                + "        public const int SiblingTuning = 7;\n"
                + "    }\n"
                + "}\n");

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveE2EFixturePath(),
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk,
                additionalAssemblySourcePaths: null,
                changedSiblingSourcePaths: new[] { siblingPath });

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.siblingConstDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.siblingConstDriftWarnings,
                Has.Some.EqualTo(
                    "const io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadSiblingConstDefinitions.SiblingTuning is 7 in the edited source but 6 in the compiled assembly; edits outside method bodies never take effect through hot reload - a method body patched in the same run still compiles against the compiled assembly and keeps the old value, so nothing runs with 7 yet. This warning repeats on every reload while the two values differ. Run 'uloop compile' to apply this change."),
                "Sibling const drift must use the same warning text as an edited-file const drift.\n"
                + string.Join("\n", result.Output.siblingConstDriftWarnings));
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.EqualTo(
                    "const io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadSiblingConstDefinitions.SiblingTuning is 7 in the edited source but 6 in the compiled assembly; edits outside method bodies never take effect through hot reload - a method body patched in the same run still compiles against the compiled assembly and keeps the old value, so nothing runs with 7 yet. This warning repeats on every reload while the two values differ. Run 'uloop compile' to apply this change."),
                "Sibling const-drift warnings must stay on siblingConstDriftWarnings, not declarationDriftWarnings.");
        }

        /// <summary>
        /// What: a changed sibling const whose type the sibling names only through another file's
        /// global using is still compared with the compiled value and reported as drifted.
        /// </summary>
        [Test]
        public async Task Run_WithChangedSiblingConstOfGlobalUsingEnumType_EmitsSiblingConstDriftWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string siblingPath = Path.Combine(directory, "SiblingGlobalUsingEnumConstDrift.cs");
            File.WriteAllText(
                siblingPath,
                "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n"
                + "{\n"
                + "    public static class HotReloadSiblingConstDefinitions\n"
                + "    {\n"
                + "        public const HotReloadGlobalUsingMode SiblingMode = HotReloadGlobalUsingMode.Second;\n"
                + "    }\n"
                + "}\n");

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveE2EFixturePath(),
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk,
                additionalAssemblySourcePaths: null,
                changedSiblingSourcePaths: new[] { siblingPath });

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.siblingConstDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.siblingConstDriftWarnings,
                Has.Some.Contain("HotReloadSiblingConstDefinitions.SiblingMode is 2 in the edited source but 1"),
                "The sibling const must bind its enum type through the assembly's global using.\n"
                + string.Join("\n", result.Output.siblingConstDriftWarnings));
        }

        /// <summary>
        /// What: editing only an enum member value emits the dedicated const-drift warning and
        /// does not also emit the generic outside-method-body warning.
        /// </summary>
        [Test]
        public async Task Run_WithEnumMemberValueOnlyEdit_EmitsConstDriftWithoutOutsideBodyWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk.Replace(
                "Active = 1",
                "Active = 2",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: enum member value must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, "EnumMemberOnlyDriftWarning.cs");
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.Some.Contain("HotReloadE2EMode.Active").And.Contain("is 2 in the edited source but 1"),
                "Enum-member-only edits must keep the dedicated const-drift warning.\n"
                + string.Join("\n", result.Output.files[0].declarationDriftWarnings));
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "Enum-member-only edits must not also emit the generic outside-body warning.");
        }

        /// <summary>
        /// What: a transform run over a source that adds a member to a compiled enum reports that
        /// member as "<enum display name>.<member>", so the Editor can keep the file out of the
        /// companion ledger.
        /// </summary>
        [Test]
        public async Task Run_WithMemberAddedToCompiledEnum_ReportsAddedEnumMemberName()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk.Replace(
                "Active = 1",
                "Active = 1,\n        Paused = 2",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: an enum member must be added.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, "AddedEnumMemberName.cs");
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(
                result.Output.files[0].addedEnumMemberNames,
                Is.EqualTo(new[] { "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadE2EMode.Paused" }));
        }

        /// <summary>
        /// What: a non-const field initializer change still emits the generic outside-method-body
        /// warning (const stripping must not hide ordinary field initializer drift).
        /// </summary>
        [Test]
        public async Task Run_WithNonConstFieldInitializerEdit_StillEmitsOutsideBodyWarning()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk.Replace(
                "private int _secret = 10;",
                "private int _secret = 12;",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: field initializer must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, "NonConstFieldInitializerDrift.cs");
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].declarationDriftWarnings, Is.Not.Null);
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.Some.Contain("Edits outside method bodies"),
                "Non-const field initializer edits must still emit the outside-body warning.");
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in NonConstFieldInitializerDrift.cs (field initializer: _secret) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
        }

        /// <summary>
        /// What: only an edit that waits for a compile is listed as unapplied, next to an edited
        /// method body and an added field or constant, which hot reload applies. A constant and an
        /// enum member are named without a snapshot as well, which a file without methods never has.
        /// </summary>
        [TestCase("private int _secret = 10;", "private int _secret = 12;", true, "field initializer: _secret")]
        [TestCase("private const int TuningConst = 3;", "private const int TuningConst = 4;", true, "const: TuningConst")]
        [TestCase("private const int TuningConst = 3;", "private const int TuningConst = 4;", false, "const: TuningConst")]
        [TestCase("Active = 1", "Active = 1,\n        Paused = 2", true, "enum member: Paused|fields, initializers, or attributes")]
        [TestCase("Active = 1", "Active = 1,\n        Paused = 2", false, "enum member: Paused")]
        [TestCase("Active = 1", "Active = 5", false, "enum member: Active")]
        [TestCase("private int _secret = 10;", "private int _secret = 10;\n        private int _added = 3;", true, "")]
        [TestCase("private int _secret = 10;", "private int _secret = 10;\n        private const int Added = 3;", true, "")]
        public async Task Run_ListsOnlyEditsThatWaitForACompileAsUnapplied(
            string compiled,
            string edited,
            bool hasSnapshot,
            string expectedLabels)
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk
                .Replace(compiled, edited, StringComparison.Ordinal)
                .Replace("return _secret + delta;", "return _secret + delta + 1;", StringComparison.Ordinal);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, "UnappliedEdit.cs");
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: hasSnapshot ? onDisk : null);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Empty, "Precondition: the method body must be edited too.");
            Assert.That(
                result.Output.files[0].unappliedEditWarnings,
                Is.EqualTo(Array.ConvertAll(
                    expectedLabels.Split('|', StringSplitOptions.RemoveEmptyEntries),
                    label => "Edits outside method bodies in UnappliedEdit.cs (" + label
                        + ") since the last compile are not applied by hot reload; run uloop compile to pick them up.")));
        }

        /// <summary>
        /// What: adding a using directive plus a method-body edit does not emit the
        /// outside-method-body drift warning, and the body edit is still Patched.
        /// </summary>
        [Test]
        public async Task Run_UsingDirectiveOnlyPlusBodyEdit_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UsingDirectiveOnlyPlusBodyEdit.cs";
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = onDisk.Replace(
                "using UnityEngine;\n",
                "using UnityEngine;\nusing System.Text;\n",
                StringComparison.Ordinal);
            editedSource = editedSource.Replace(
                "return _secret + delta;",
                "return _secret + delta + 1;",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: using and body must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);

            bool foundCompute = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == nameof(HotReloadE2EFixture.ComputeWithPrivate))
                {
                    foundCompute = true;
                    break;
                }
            }

            Assert.That(foundCompute, Is.True, "Body edit must still emit a Patched ComputeWithPrivate entry.");
        }

        private const string ExpectedExplicitAccessorSkipReason =
            "Getters, setters, property init accessors, and indexer accessors with no matching accessor on the compiled type, and explicit interface or indexer init accessors, are skipped; "
            + "run 'uloop compile' to apply accessor edits.";

        private const string ExpectedSetOnlyPropertySkipReason =
            "Added properties with only a setter are skipped; the shim requires a getter identity. "
            + "Run 'uloop compile' to add the property.";

        /// <summary>
        /// What: adding an expression-bodied property plus a method-body edit emits the getter
        /// as an added member and does not emit the outside-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_AddedExpressionBodiedPropertyPlusBodyEdit_EmitsGetterWithoutOutsideBodyWarning()
        {
            const string fileName = "AddedExpressionBodiedPropertyDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource =>
                {
                    string next = editedSource.Replace(
                        "        public int Counter;",
                        "        public int AddedProbe => 7;\n\n        public int Counter;",
                        StringComparison.Ordinal);
                    return next.Replace(
                        "return _secret + delta;",
                        "return _secret + delta + 1;",
                        StringComparison.Ordinal);
                });

            AssertEmittedWithoutSkip(result, "get_AddedProbe");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            AssertPatchedComputeWithPrivate(result);
        }

        /// <summary>
        /// What: adding a setter-only property plus a method-body edit skips the setter, because
        /// an added property needs a getter identity, and does not emit the outside-body warning.
        /// </summary>
        [Test]
        public async Task Run_AddedSetterOnlyPropertyPlusBodyEdit_SkipsSetterWithoutOutsideBodyWarning()
        {
            const string fileName = "AddedSetterOnlyPropertyDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource =>
                {
                    string next = editedSource.Replace(
                        "        public int Counter;",
                        "        public int AddedSetterOnly { set { } }\n\n        public int Counter;",
                        StringComparison.Ordinal);
                    return next.Replace(
                        "return _secret + delta;",
                        "return _secret + delta + 1;",
                        StringComparison.Ordinal);
                });

            AssertSkippedContains(result, "set_AddedSetterOnly", ExpectedSetOnlyPropertySkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            AssertPatchedComputeWithPrivate(result);
        }

        /// <summary>
        /// What: adding an auto-property plus a method-body edit emits both accessors as added
        /// members and does not emit the outside-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_AddedAutoPropertyPlusBodyEdit_EmitsAccessorsWithoutOutsideBodyWarning()
        {
            const string fileName = "AddedAutoPropertyDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource =>
                {
                    string next = editedSource.Replace(
                        "        public int Counter;",
                        "        public int AddedAuto { get; set; }\n\n        public int Counter;",
                        StringComparison.Ordinal);
                    return next.Replace(
                        "return _secret + delta;",
                        "return _secret + delta + 1;",
                        StringComparison.Ordinal);
                });

            AssertEmittedWithoutSkip(result, "get_AddedAuto");
            AssertEmittedWithoutSkip(result, "set_AddedAuto");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            AssertPatchedComputeWithPrivate(result);
        }

        /// <summary>
        /// What: rewriting an existing property getter body still emits that getter as Patched
        /// and does not emit the outside-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_ExistingPropertyGetterBodyEdit_KeepsPatchedGetterWithoutOutsideBodyWarning()
        {
            const string fileName = "ExistingPropertyGetterBodyEdit.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                editedSource => editedSource.Replace(
                    "get { return _secret; }",
                    "get { return _secret + 1; }",
                    StringComparison.Ordinal));

            bool foundGetter = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == "get_ExplicitBodyGetter")
                {
                    foundGetter = true;
                    break;
                }
            }

            Assert.That(foundGetter, Is.True, "Existing getter body edit must stay Patched.");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: editing only the getter of an existing getter+setter property patches the getter
        /// and leaves the setter it did not touch off the Skipped list, without outside-body drift.
        /// </summary>
        [Test]
        public async Task Run_ExistingGetterAndSetterProperty_GetterBodyEdit_PatchesTheGetterAndLeavesTheUnchangedSetterOut()
        {
            const string fileName = "ExistingGetterAndSetterPropertyGetterEdit.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedShapeCopyAsync(
                fileName,
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "get { return _value; }",
                    "get { return _value + 1; }"));

            AssertEmittedWithoutSkip(result, "get_Value");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
            AssertSkippedDoesNotContain(result, "set_Value");
        }

        /// <summary>
        /// What: editing both accessor bodies of an existing getter+setter property patches both
        /// accessors, without an outside-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_ExistingGetterAndSetterProperty_BothBodiesEdited_PatchesBothAccessors()
        {
            const string fileName = "ExistingGetterAndSetterPropertyBothEdited.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedShapeCopyAsync(
                fileName,
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "get { return _value; }", "get { return _value + 1; }"),
                    "set { _value = value; }",
                    "set { _value = value + 1; }"));

            AssertEmittedWithoutSkip(result, "get_Value");
            AssertEmittedWithoutSkip(result, "set_Value");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: editing only the getter of an existing getter+init property leaves the init
        /// accessor it did not touch off the Skipped list. init is reported through set_.
        /// </summary>
        [Test]
        public async Task Run_ExistingGetterAndInitProperty_GetterBodyEdit_LeavesTheUnchangedInitOut()
        {
            const string fileName = "ExistingGetterAndInitPropertyGetterEdit.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedShapeCopyAsync(
                fileName,
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "get { return _initialized; }",
                    "get { return _initialized + 1; }"));

            AssertEmittedWithoutSkip(result, "get_Initialized");
            AssertSkippedDoesNotContain(result, "set_Initialized");
        }

        /// <summary>
        /// What: a getter-only edit leaves an unchanged setter whose switch the worker annotates off
        /// the Skipped list. The annotated setter no longer equals its own snapshot text, so only a
        /// compare against the unannotated tree recognizes it as unchanged.
        /// </summary>
        [Test]
        public async Task Run_ExistingPropertyWithASwitchSetter_GetterBodyEdit_LeavesTheUnchangedSetterOut()
        {
            const string fileName = "ExistingSwitchSetterPropertyGetterEdit.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedShapeCopyAsync(
                fileName,
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "get { return _mode; }",
                    "get { return _mode + 1; }"));

            AssertEmittedWithoutSkip(result, "get_Mode");
            AssertSkippedDoesNotContain(result, "set_Mode");
        }

        /// <summary>
        /// What: an attribute added to an existing property, with both accessor bodies untouched,
        /// patches the getter (its compare covers the declaration), leaves the setter off the
        /// Skipped list, and names the property in the outside-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_ExistingProperty_DeclarationOnlyEdit_LeavesTheUnchangedSetterOutAndWarnsDrift()
        {
            const string fileName = "ExistingPropertyDeclarationOnlyEdit.cs";
            TransformWorkerClientResult result = await RunWorkerOnEditedShapeCopyAsync(
                fileName,
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "        public int Value\n",
                    "        [System.Obsolete]\n        public int Value\n"));

            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in ExistingPropertyDeclarationOnlyEdit.cs (property: Value) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
            AssertEmittedWithoutSkip(result, "get_Value");
            AssertSkippedDoesNotContain(result, "set_Value");
        }

        /// <summary>
        /// What: a property the snapshot does not declare emits its setter as an entry, and the
        /// property is still not read as an edit outside method bodies because it stays marked as
        /// added to the current tree.
        /// </summary>
        [Test]
        public async Task Run_PropertyAbsentFromSnapshot_SetterIsEmittedWithoutDriftWarning()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            string snapshotSource = ReplaceUniqueFragment(
                onDisk,
                "        public int Value\n"
                + "        {\n"
                + "            get { return _value; }\n"
                + "            set { _value = value; }\n"
                + "        }\n",
                string.Empty);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: snapshotSource);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertEmittedWithoutSkip(result, "set_Value");
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "A property the snapshot lacks must be stripped from the current tree before the compare.");
        }

        /// <summary>
        /// What: a snapshot that duplicates a method key falls back to no-baseline behavior
        /// (same entries as a null snapshot, empty unchangedMethods) and sets
        /// baselineDisabledByDuplicateKeys so the orchestrator can warn.
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDuplicateMethodKey_FallsBackToNoBaseline()
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            const string queryPrivateBlock =
                @"        [MethodImpl(MethodImplOptions.NoInlining)]
        public int QueryPrivate()
        {
            int[] values = { 1, 2, 3 };
            return (from value in values where value < _secret select value).Count();
        }
";
            Assert.That(onDisk, Does.Contain("public int QueryPrivate()"));
            // Duplicate the method inside HotReloadE2EFixture so BuildSyntaxMethodKey collides.
            const string classCloseMarker =
                "            return token.N;\n        }\n    }\n\n    /// <summary>\n    /// Internal type used only by";
            int markerIndex = onDisk.IndexOf(classCloseMarker, StringComparison.Ordinal);
            Assert.That(markerIndex, Is.GreaterThan(0), "Could not locate HotReloadE2EFixture class close for duplicate insert.");
            int insertAt = onDisk.IndexOf("\n    }\n\n    /// <summary>", markerIndex, StringComparison.Ordinal);
            Assert.That(insertAt, Is.GreaterThan(0));
            string snapshotSource = onDisk.Insert(insertAt + 1, queryPrivateBlock);

            TransformWorkerClientResult baseline = await RunWorkerOnE2EFixtureAsync();
            TransformWorkerClientResult withCollision = await RunWorkerOnE2EFixtureAsync(snapshotSource);
            Assert.That(baseline.Success, Is.True, baseline.ErrorMessage);
            Assert.That(withCollision.Success, Is.True, withCollision.ErrorMessage);
            Assert.That(
                withCollision.Output.unchangedMethods == null
                || withCollision.Output.unchangedMethods.Length == 0,
                Is.True,
                "Duplicate-key fallback must not report unchanged methods.");
            Assert.That(
                withCollision.Output.files[0].baselineDisabledByDuplicateKeys,
                Is.True,
                "Duplicate-key fallback must set baselineDisabledByDuplicateKeys.");

            HashSet<string> baselineKeys = CollectEntryKeys(baseline.Output.entries);
            HashSet<string> collisionKeys = CollectEntryKeys(withCollision.Output.entries);
            Assert.That(collisionKeys, Is.EquivalentTo(baselineKeys));
        }

        /// <summary>
        /// What: after arity normalization, void F(int) and void F&lt;T&gt;(int) no longer share a
        /// syntax key, so an identical self-snapshot treats both as unchanged (no entries).
        /// </summary>
        [Test]
        public async Task Run_WithSelfSnapshotOnArityDistinctMethods_TreatsBothUnchanged()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            Assert.That(onDisk, Does.Contain("HotReloadKeyNormalizationFixture"));

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].baselineDisabledByDuplicateKeys, Is.False);
            Assert.That(
                result.Output.entries,
                Is.Empty,
                "Arity-distinct methods must not disable baseline; got entries: "
                + FormatEntryMethodNames(result.Output.entries));

            int unchangedFCount = 0;
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                if (unchanged.methodName == nameof(HotReloadKeyNormalizationFixture.F)
                    && unchanged.typeMetadataName != null
                    && unchanged.typeMetadataName.Contains(
                        nameof(HotReloadKeyNormalizationFixture),
                        StringComparison.Ordinal))
                {
                    unchangedFCount++;
                }
            }

            Assert.That(
                unchangedFCount,
                Is.EqualTo(2),
                "Both F(int) and F<T>(int) must appear in unchangedMethods after arity normalization.");
        }

        /// <summary>
        /// What: a generic method whose parameter type cannot be resolved no longer matches its
        /// compiled signature, and its skip reason names that type instead of calling it an added
        /// generic method, so the caller sees the missing type rather than a generic-method limit.
        /// </summary>
        [Test]
        public async Task Run_GenericMethodWhoseParameterTypeDoesNotResolve_IsSkippedNamingTheType()
        {
            const string fileName = "HotReloadShapeFixtures.cs";
            string onDisk = File.ReadAllText(ResolveShapeFixturePath());
            string editedSource = onDisk.Replace(
                "public int F<T>(int x)",
                "public int F<T>(HotReloadMissingAlias x)",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: the generic parameter must change.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            // Why "F`1(": the method label carries the generic arity, and "F(" would match the
            // non-generic F(System.Int32) instead.
            AssertHasSkip(result, "F`1(", "HotReloadMissingAlias");
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
            {
                string rendered = HotReloadWorkerReasonText.Render(skipped.reason);
                Assert.That(
                    rendered,
                    Does.Not.Contain("Added generic methods are skipped"),
                    skipped.method + ": " + rendered);
            }
        }

        /// <summary>
        /// What: after including ExplicitInterfaceSpecifier in syntax keys, IA.Run and IB.Run no
        /// longer collide, so an identical self-snapshot treats both as unchanged.
        /// </summary>
        [Test]
        public async Task Run_WithSelfSnapshotOnExplicitInterfaceMethods_TreatsBothUnchanged()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            Assert.That(onDisk, Does.Contain("HotReloadExplicitInterfaceKeyFixture"));

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].baselineDisabledByDuplicateKeys, Is.False);
            Assert.That(
                result.Output.entries,
                Is.Empty,
                "Explicit-interface methods must not disable baseline; got entries: "
                + FormatEntryMethodNames(result.Output.entries));

            int unchangedRunCount = 0;
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                // Why EndsWith(".Run"): Roslyn reports explicit-interface methodSymbol.Name as
                // "IHotReloadKeyNormA.Run" (not bare "Run").
                bool isExplicitFixture =
                    unchanged.typeMetadataName != null
                    && unchanged.typeMetadataName.Contains(
                        nameof(HotReloadExplicitInterfaceKeyFixture),
                        StringComparison.Ordinal);
                bool isRunName =
                    unchanged.methodName != null
                    && unchanged.methodName.EndsWith(".Run", StringComparison.Ordinal);
                if (isExplicitFixture && isRunName)
                {
                    unchangedRunCount++;
                }
            }

            Assert.That(
                unchangedRunCount,
                Is.EqualTo(2),
                "Both IA.Run and IB.Run must appear in unchangedMethods after key qualification.");
        }

        /// <summary>
        /// What: private void Start on MonoBehaviour gets a direct lifecycleNote; POCO Start and
        /// public/parameterized Start on MonoBehaviour do not (name-only notes would flag all).
        /// </summary>
        [Test]
        public async Task Run_WithStartLifecycleGates_EmitsNoteOnlyForPrivateVoidMonoBehaviour()
        {
            string monoPrivateSource =
                "using UnityEngine;\n"
                + "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecycleMonoPrivateStartFixture : MonoBehaviour\n"
                + "{\n"
                + "    private void Start()\n"
                + "    {\n"
                + "        int x = 1;\n"
                + "        x += 1;\n"
                + "    }\n"
                + "}\n}\n";
            string pocoSource =
                "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecyclePocoStartFixture\n"
                + "{\n"
                + "    private void Start()\n"
                + "    {\n"
                + "        int x = 1;\n"
                + "        x += 1;\n"
                + "    }\n"
                + "}\n}\n";
            string monoPublicSource =
                "using UnityEngine;\n"
                + "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecycleMonoPublicStartFixture : MonoBehaviour\n"
                + "{\n"
                + "    public void Start()\n"
                + "    {\n"
                + "        int x = 1;\n"
                + "        x += 1;\n"
                + "    }\n"
                + "}\n}\n";
            string monoParameterizedSource =
                "using UnityEngine;\n"
                + "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecycleMonoParamStartFixture : MonoBehaviour\n"
                + "{\n"
                + "    private void Start(int delay)\n"
                + "    {\n"
                + "        int x = delay;\n"
                + "        x += 1;\n"
                + "    }\n"
                + "}\n}\n";

            TransformWorkerEntryDto monoPrivateEntry =
                await RunWorkerAndFindEntryAsync(
                    monoPrivateSource, "LifecycleMonoPrivateStart.cs", "Start");
            Assert.That(monoPrivateEntry.lifecycleNote, Is.Not.Null.And.Not.Empty);
            Assert.That(
                monoPrivateEntry.lifecycleNote,
                Does.Contain("Start is a one-shot lifecycle method"));

            TransformWorkerEntryDto pocoEntry =
                await RunWorkerAndFindEntryAsync(pocoSource, "LifecyclePocoStart.cs", "Start");
            Assert.That(
                pocoEntry.lifecycleNote,
                Is.Null.Or.Empty,
                "POCO Start must not get a lifecycle note.");

            TransformWorkerEntryDto monoPublicEntry =
                await RunWorkerAndFindEntryAsync(
                    monoPublicSource, "LifecycleMonoPublicStart.cs", "Start");
            Assert.That(
                monoPublicEntry.lifecycleNote,
                Is.Null.Or.Empty,
                "public void Start on MonoBehaviour must not get a lifecycle note.");

            TransformWorkerEntryDto monoParameterizedEntry =
                await RunWorkerAndFindEntryAsync(
                    monoParameterizedSource, "LifecycleMonoParamStart.cs", "Start");
            Assert.That(
                monoParameterizedEntry.lifecycleNote,
                Is.Null.Or.Empty,
                "private void Start(int) must not get a lifecycle note.");
        }

        /// <summary>
        /// What: with an identical snapshot, property getters with bodies are listed in
        /// unchangedMethods as get_&lt;Name&gt; (Skipped-only accessors would leave them out), and
        /// no set or init body is reported as Skipped.
        /// </summary>
        [Test]
        public async Task Run_WithIdenticalSnapshotOnPropertyGetterFixture_ListsGettersUnchangedAndSkipsNoSetter()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            Assert.That(onDisk, Does.Contain(nameof(HotReloadPropertyGetterFixture)));

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: onDisk);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.unchangedMethods, Is.Not.Null);

            HashSet<string> unchangedNames = new HashSet<string>();
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                if (unchanged.typeMetadataName != null
                    && unchanged.typeMetadataName.Contains(nameof(HotReloadPropertyGetterFixture)))
                {
                    unchangedNames.Add(unchanged.methodName);
                }
            }

            Assert.That(
                unchangedNames,
                Does.Contain("get_HeightAmplitude"),
                "Unedited expression-bodied getter must appear in unchangedMethods; got: "
                + string.Join(", ", unchangedNames));
            Assert.That(
                unchangedNames,
                Does.Contain("get_Score"),
                "Unedited block getter must appear in unchangedMethods; got: "
                + string.Join(", ", unchangedNames));
            AssertSkippedDoesNotContain(result, "set_Value");
            AssertSkippedDoesNotContain(result, "set_Initialized");
            AssertSkippedDoesNotContain(result, "set_Mode");
        }

        /// <summary>
        /// What: when only a property getter body differs from the snapshot, the worker emits a
        /// get_&lt;Name&gt; entry (Skipped for accessors would leave entries empty for that edit).
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDifferingOnlyInGetter_EmitsGetAccessorEntry()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            string snapshotSource = onDisk.Replace(
                "public static float HeightAmplitude => 5f;",
                "public static float HeightAmplitude => 6f;",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: snapshotSource);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Null);

            bool foundGetter = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == "get_HeightAmplitude")
                {
                    foundGetter = true;
                    Assert.That(
                        entry.parameterTypeFullNames == null
                        || entry.parameterTypeFullNames.Length == 0,
                        "Getter entries must have zero parameters.");
                }
            }

            Assert.That(
                foundGetter,
                Is.True,
                "Edited get_HeightAmplitude must appear in entries; got: "
                + FormatEntryMethodNames(result.Output.entries)
                + "; skipped="
                + FormatSkippedMethodNames(result.Output.skipped));
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "Getter-body-only edits must not emit the outside-method-body drift warning.");
        }

        /// <summary>
        /// What: editing only an instance block getter emits get_Score with a successful shim
        /// compile (covers __instance injection + private field rewrite + BlockSyntax path).
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDifferingOnlyInBlockGetter_EmitsGetScoreEntry()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            string snapshotSource = onDisk.Replace(
                "return _score;",
                "return _score + 1;",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: snapshotSource);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Has.None.Contain("Edits outside method bodies"),
                "Block getter-body-only edits must not emit outside-method-body drift.");

            bool foundGetter = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == "get_Score")
                {
                    foundGetter = true;
                }
            }

            Assert.That(
                foundGetter,
                Is.True,
                "Edited get_Score must appear in entries; got: "
                + FormatEntryMethodNames(result.Output.entries));
        }

        /// <summary>
        /// What: a namespace-scoped using alias of the same name as a sibling global using alias
        /// keeps only the local alias in the shim. Flattening both into one namespace is CS1537,
        /// even though C# lets the inner alias shadow the global one.
        /// </summary>
        [Test]
        public async Task Run_WithLocalAliasShadowingGlobalAlias_KeepsLocalAliasOnly()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);

            string editedSource =
                "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n"
                + "{\n"
                + "    using AliasProbe = System.Text.StringBuilder;\n"
                + "\n"
                + "    internal class HotReloadAliasShadowFixture\n"
                + "    {\n"
                + "        public string Build()\n"
                + "        {\n"
                + "            AliasProbe builder = new AliasProbe();\n"
                + "            builder.Append(\"ok\");\n"
                + "            return builder.ToString();\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
            string globalSource = "global using AliasProbe = System.Collections.Generic.List<int>;\n";
            string sourcePath = Path.Combine(directory, "AliasShadowEdited.cs");
            string globalPath = Path.Combine(directory, "AliasShadowGlobal.cs");
            File.WriteAllText(sourcePath, editedSource);
            File.WriteAllText(globalPath, globalSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                "Library/UloopHotReload/TestSources/AliasShadowEdited.cs",
                snapshotSource: null,
                additionalAssemblySourcePaths: new[] { globalPath });

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].parseErrors, Is.Empty);
            Assert.That(
                result.Output.shimSource,
                Does.Contain("using AliasProbe = System.Text.StringBuilder"));
            Assert.That(
                result.Output.shimSource,
                Does.Not.Contain("using AliasProbe = System.Collections.Generic.List<int>"),
                "Local AliasProbe must shadow the sibling global alias; both in one namespace is CS1537.");
        }

        /// <summary>
        /// What: when only a property setter body differs from the snapshot, the setter is emitted
        /// as an entry and the unchanged getter stays out of entries (both compares are per
        /// accessor, not whole-property).
        /// </summary>
        [Test]
        public async Task Run_WithSnapshotDifferingOnlyInSetter_EmitsTheSetterEntry()
        {
            string sourcePath = ResolveShapeFixturePath();
            string onDisk = File.ReadAllText(sourcePath);
            string snapshotSource = onDisk.Replace(
                "set { _value = value; }",
                "set { _value = value + 1; }",
                StringComparison.Ordinal);
            Assert.That(snapshotSource, Is.Not.EqualTo(onDisk), "Precondition: setter must differ.");

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveShapeFixtureProjectRelativePath(),
                snapshotSource: snapshotSource);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertEmittedWithoutSkip(result, "set_Value");
            if (result.Output.entries != null)
            {
                foreach (TransformWorkerEntryDto entry in result.Output.entries)
                {
                    Assert.That(
                        entry.methodName,
                        Is.Not.EqualTo("get_Value"),
                        "Setter-only edits must not emit Patched get_Value.");
                }
            }

            bool foundUnchangedGetter = false;
            if (result.Output.unchangedMethods != null)
            {
                foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
                {
                    if (unchanged.methodName == "get_Value")
                    {
                        foundUnchangedGetter = true;
                    }
                }
            }

            Assert.That(
                foundUnchangedGetter,
                Is.True,
                "Unedited get_Value must appear in unchangedMethods after a setter-only edit.");
        }

        /// <summary>
        /// What: an edited set accessor of a compiled property emits a transplant set_ entry that
        /// takes the property type, while the unedited getter is recorded as unchanged.
        /// </summary>
        [Test]
        public async Task Run_SetterBodyEdited_EmitsSetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterBodyEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 1001", "value + 1002"));

            AssertEmittedWithoutSkip(result, "set_Stored");
            TransformWorkerEntryDto entry = FindEntryNamed(result, "set_Stored");
            Assert.That(entry.parameterTypeFullNames, Is.EqualTo(new[] { "System.Int32" }));
            Assert.That(entry.patchKind, Is.EqualTo("transplant"));
            Assert.That(HasSetterFixtureUnchangedRow(result, "get_Stored"), Is.True, "get_Stored must be unchanged.");
            AssertNoEntryNamed(result, "get_Stored");
        }

        /// <summary>
        /// What: a getter-only edit records the untouched bodied setter as unchanged (with its one
        /// parameter type) so an earlier setter patch is reverted, and reports it nowhere else.
        /// </summary>
        [Test]
        public async Task Run_GetterBodyEdited_RecordsTheSetterAsUnchanged()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterBodyEditedSetterUnchanged.cs",
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "get { return _stored; }\n            set { _stored = value + 1001; }",
                    "get { return _stored + 1; }\n            set { _stored = value + 1001; }"));

            AssertEmittedWithoutSkip(result, "get_Stored");
            TransformWorkerUnchangedMethodDto unchangedSetter = FindSetterFixtureUnchangedRowOrNull(result, "set_Stored");
            Assert.That(unchangedSetter, Is.Not.Null, "set_Stored must be unchanged.");
            Assert.That(unchangedSetter.parameterTypeFullNames, Is.EqualTo(new[] { "System.Int32" }));
            AssertNoEntryNamed(result, "set_Stored");
            AssertSkippedDoesNotContain(result, "set_Stored");
        }

        /// <summary>
        /// What: when a property is untouched, both its getter and its bodied setter are recorded as
        /// unchanged against the baseline.
        /// </summary>
        [Test]
        public async Task Run_UnchangedBodiedProperty_RecordsBothAccessorsAsUnchanged()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "UnchangedBodiedProperty.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_stored + 4004", "_stored + 4005"));

            Assert.That(HasSetterFixtureUnchangedRow(result, "get_Stored"), Is.True, "get_Stored must be unchanged.");
            Assert.That(HasSetterFixtureUnchangedRow(result, "set_Stored"), Is.True, "set_Stored must be unchanged.");
        }

        /// <summary>
        /// What: without a baseline, every bodied setter of a compiled property is emitted as an
        /// entry (block, static, expression-bodied, and lambda-capturing alike).
        /// </summary>
        [Test]
        public async Task Run_WithoutBaseline_EmitsEveryBodiedSetter()
        {
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveSetterFixturePath(),
                SetterFixtureProjectRelativePath);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertEmittedWithoutSkip(result, "set_Stored");
            FindEntryNamed(result, "set_StaticStored");
            FindEntryNamed(result, "set_ArrowStored");
            FindEntryNamed(result, "set_LambdaStored");
        }

        /// <summary>
        /// What: an edited expression-bodied set accessor emits a set_ entry without a skip row.
        /// </summary>
        [Test]
        public async Task Run_ArrowBodiedSetterEdited_EmitsSetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "ArrowBodiedSetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 3003", "value + 3004"));

            AssertEmittedWithoutSkip(result, "set_ArrowStored");
        }

        /// <summary>
        /// What: an edited setter of a static property emits a set_ entry without a skip row.
        /// </summary>
        [Test]
        public async Task Run_StaticPropertySetterEdited_EmitsSetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "StaticPropertySetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 2002", "value + 2003"));

            AssertEmittedWithoutSkip(result, "set_StaticStored");
        }

        /// <summary>
        /// What: an edited setter whose lambda reads a private field is emitted as a delegation
        /// entry, like a getter or method with the same body shape.
        /// </summary>
        [Test]
        public async Task Run_SetterWithLambdaPrivateAccessEdited_EmitsDelegationEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterWithLambdaPrivateAccessEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_stored + 6006", "_stored + 6007"));

            TransformWorkerEntryDto entry = FindEntryNamed(result, "set_LambdaStored");
            Assert.That(entry.patchKind, Is.EqualTo(HotReloadConstants.PatchKindDelegation));
        }

        /// <summary>
        /// What: a set accessor added to a getter-only property has no compiled setter to patch, so
        /// it stays Skipped with the accessor reason and emits no entry.
        /// </summary>
        [Test]
        public async Task Run_SetterAddedToGetterOnlyProperty_StaysSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterAddedToGetterOnlyProperty.cs",
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "get { return _stored + 4004; }",
                    "get { return _stored + 4004; }\n            set { _stored = value; }"));

            AssertSkippedContains(result, "set_GetterOnly", ExpectedExplicitAccessorSkipReason);
            AssertNoEntryNamed(result, "set_GetterOnly");
        }

        /// <summary>
        /// What: an edited init accessor whose compiled accessor is also init is emitted as an entry
        /// with no Skipped row.
        /// </summary>
        [Test]
        public async Task Run_InitAccessorBodyEdited_IsEmitted()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "InitAccessorBodyEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 5005", "value + 5006"));

            AssertEmittedWithoutSkip(result, "set_InitStored");
        }

        /// <summary>
        /// What: a source set accessor whose compiled accessor is init-only stays Skipped with the
        /// accessor reason and no entry, since the compiled property has no ordinary setter to patch.
        /// </summary>
        [Test]
        public async Task Run_CompiledInitAccessorNowSetInSource_StaysSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "CompiledInitNowSet.cs",
                onDisk => ReplaceUniqueFragment(
                    onDisk,
                    "init { _stored = value + 5005; }",
                    "set { _stored = value + 5006; }"));

            AssertSkippedContains(result, "set_InitStored", ExpectedExplicitAccessorSkipReason);
            AssertNoEntryNamed(result, "set_InitStored");
        }

        /// <summary>
        /// What: a setter whose property became static since the last compile stays Skipped with the
        /// accessor reason and no entry, since a static shim would not match the compiled instance
        /// setter's shape.
        /// </summary>
        [Test]
        public async Task Run_SetterOfPropertyMadeStatic_StaysSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterOfPropertyMadeStatic.cs",
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "public int Widened", "public static int Widened"),
                    "value + 1212",
                    "value + 1213"));

            AssertSkippedContains(result, "set_Widened", ExpectedExplicitAccessorSkipReason);
            AssertNoEntryNamed(result, "set_Widened");
        }

        /// <summary>
        /// What: a setter-body-only edit is not read as an edit outside method bodies, because the
        /// patched setter body is stripped before the declaration compare.
        /// </summary>
        [Test]
        public async Task Run_SetterBodyOnlyEdit_DoesNotEmitOutsideBodyWarning()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterBodyOnlyEditDrift.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 1001", "value + 1002"));

            Assert.That(
                result.Output.files[0].declarationDriftWarnings ?? Array.Empty<string>(),
                Has.None.Contain("Edits outside method bodies"));
        }

        /// <summary>
        /// What: when both accessors of a property are emitted, each entry carries the line span of
        /// its own accessor and the two spans do not overlap, so compile errors and pause points can
        /// tell the getter from the setter.
        /// </summary>
        [Test]
        public async Task Run_GetterAndSetterBothEdited_EntriesCarryTheirOwnAccessorLineSpans()
        {
            const string editedGetter = "get { return _stored + 1; }";
            const string editedSetter = "set { _stored = value + 1002; }";
            string editedSource = ReplaceUniqueFragment(
                File.ReadAllText(ResolveSetterFixturePath()),
                "get { return _stored; }\n            set { _stored = value + 1001; }",
                editedGetter + "\n            " + editedSetter);
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterAndSetterBothEditedSpans.cs",
                onDisk => editedSource);

            int getterLine = FindLineNumberContaining(editedSource, editedGetter);
            int setterLine = FindLineNumberContaining(editedSource, editedSetter);
            TransformWorkerEntryDto getter = FindEntryNamed(result, "get_Stored");
            TransformWorkerEntryDto setter = FindEntryNamed(result, "set_Stored");
            Assert.That((getter.sourceStartLine, getter.sourceEndLine), Is.EqualTo((getterLine, getterLine)));
            Assert.That((setter.sourceStartLine, setter.sourceEndLine), Is.EqualTo((setterLine, setterLine)));
            Assert.That(getter.sourceEndLine, Is.LessThan(setter.sourceStartLine), "Accessor spans must not overlap.");
        }

        /// <summary>
        /// What: a getter-only property keeps the whole property declaration as its getter entry's
        /// line span.
        /// </summary>
        [Test]
        public async Task Run_GetterOnlyPropertyEdited_EntryKeepsTheWholePropertyLineSpan()
        {
            string editedSource = ReplaceUniqueFragment(
                File.ReadAllText(ResolveSetterFixturePath()),
                "_stored + 4004",
                "_stored + 4005");
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterOnlyPropertyEditedSpan.cs",
                onDisk => editedSource);

            int declarationIndex = editedSource.IndexOf("public int GetterOnly", StringComparison.Ordinal);
            int closingBraceIndex = editedSource.IndexOf("        }", declarationIndex, StringComparison.Ordinal);
            TransformWorkerEntryDto getter = FindEntryNamed(result, "get_GetterOnly");
            Assert.That(getter.sourceStartLine, Is.EqualTo(LineNumberAt(editedSource, declarationIndex)));
            Assert.That(getter.sourceEndLine, Is.EqualTo(LineNumberAt(editedSource, closingBraceIndex)));
        }

        /// <summary>
        /// What: a property whose bodied get sits beside a bodied init narrows its getter entry to
        /// the get accessor, so the unchanged init line is not covered by the getter's patch.
        /// </summary>
        [Test]
        public async Task Run_GetterBesideBodiedInitEdited_EntrySpansOnlyTheGetAccessor()
        {
            const string editedGetter = "get { return _stored + 7; }";
            string editedSource = ReplaceUniqueFragment(
                File.ReadAllText(ResolveSetterFixturePath()),
                "get { return _stored; }\n            init",
                editedGetter + "\n            init");
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterBesideBodiedInitSpan.cs",
                onDisk => editedSource);

            int getterLine = FindLineNumberContaining(editedSource, editedGetter);
            int initLine = FindLineNumberContaining(editedSource, "init { _stored = value + 5005; }");
            TransformWorkerEntryDto getter = FindEntryNamed(result, "get_InitStored");
            Assert.That((getter.sourceStartLine, getter.sourceEndLine), Is.EqualTo((getterLine, getterLine)));
            Assert.That(initLine, Is.GreaterThan(getter.sourceEndLine), "The init line must stay outside the getter span.");
        }

        /// <summary>
        /// What: an explicit interface property beside an ordinary property of the same name keeps
        /// its interface-qualified setter name, so editing only the ordinary setter emits plain
        /// set_Twin and no unchanged or Skipped row also named plain set_Twin.
        /// </summary>
        [Test]
        public async Task Run_OrdinarySetterBesideSameNameExplicitSetterEdited_RowsDoNotCollide()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "OrdinarySetterBesideExplicitTwin.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 1414", "value + 1415"));

            TransformWorkerEntryDto entry = FindEntryNamed(result, "set_Twin");
            Assert.That(entry.typeMetadataName, Does.EndWith("." + nameof(HotReloadPropertySetterTwinFixture)));
            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods ?? Array.Empty<TransformWorkerUnchangedMethodDto>())
            {
                Assert.That(unchanged.methodName, Is.Not.EqualTo("set_Twin"), "Only the edited ordinary setter is named plain set_Twin.");
            }

            AssertSkippedDoesNotContain(result, nameof(HotReloadPropertySetterTwinFixture) + ".set_Twin(");
        }

        /// <summary>
        /// What: the getter and setter shims of a property typed as a nested enum name that type
        /// qualified in their signatures (return type and value parameter), since the shim class
        /// sits outside the declaring type.
        /// </summary>
        [Test]
        public async Task Run_NestedTypePropertyAccessorsEdited_ShimSignaturesQualifyTheType()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "NestedTypePropertyAccessors.cs",
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "(Mode)(LastNested % 3)", "(Mode)(LastNested % 2)"),
                    "(int)value + 1616;",
                    "(int)value + 1626;"));

            string getterHeader = ShimSignatureOf(result, "get_NestedMode");
            string setterHeader = ShimSignatureOf(result, "set_NestedMode");
            Assert.That(getterHeader, Does.Contain(nameof(HotReloadPropertySetterNestedTypeFixture) + ".Mode get_NestedMode"));
            Assert.That(setterHeader, Does.Contain(nameof(HotReloadPropertySetterNestedTypeFixture) + ".Mode value"));
            Assert.That(setterHeader, Does.Not.Contain(" Mode value"));
        }

        /// <summary>
        /// What: a nested type inside a generic argument of the property type is qualified too, in
        /// both the getter's return type and the setter's value parameter, even when the generic
        /// type itself is written namespace-qualified.
        /// </summary>
        [Test]
        public async Task Run_GenericOfNestedTypePropertyAccessorsEdited_ShimSignaturesQualifyTheArgument()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GenericOfNestedTypePropertyAccessors.cs",
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "{ Mode.On }; }", "{ Mode.Off }; }"),
                    "value.Count + 1717",
                    "value.Count + 1718"));

            string qualifiedArgument = nameof(HotReloadPropertySetterNestedTypeFixture) + ".Mode>";
            Assert.That(ShimSignatureOf(result, "get_NestedModes"), Does.Contain(qualifiedArgument).And.Not.Contain("<Mode>"));
            Assert.That(ShimSignatureOf(result, "set_NestedModes"), Does.Contain(qualifiedArgument).And.Not.Contain("<Mode>"));
        }

        /// <summary>
        /// What: a body that names a nested type as a generic type argument by its simple name
        /// emits shim source that names that argument qualified.
        /// </summary>
        [Test]
        public async Task Run_BodyNamingNestedTypeAsGenericArgument_ShimQualifiesTheArgument()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedGenericArgumentCopyAsync(
                "NestedTypeGenericArgumentBody.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "+ 7100;", "+ 7110;"));

            string slice = SliceShimMethod(result.Output.shimSource, FindEntryNamed(result, "BodyList").shimMethodName);
            Assert.That(slice, Does.Contain(nameof(HotReloadNestedTypeGenericArgumentFixture) + ".Mode>"));
            Assert.That(slice, Does.Not.Contain("<Mode>"));
        }

        /// <summary>
        /// What: a signature whose parameter and return type name nested types as generic type
        /// arguments emits a shim signature that names both arguments qualified.
        /// </summary>
        [Test]
        public async Task Run_SignatureNamingNestedTypesAsGenericArguments_ShimQualifiesTheArguments()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedGenericArgumentCopyAsync(
                "NestedTypeGenericArgumentSignature.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "modes.Count + 7200", "modes.Count + 7210"));

            string signature = ShimSignatureOf(result, "SignatureGeneric");
            string fixtureName = nameof(HotReloadNestedTypeGenericArgumentFixture);
            Assert.That(signature, Does.Contain(fixtureName + ".Item>"));
            Assert.That(signature, Does.Contain(fixtureName + ".Mode>"));
            Assert.That(signature, Does.Not.Contain("<Mode>").And.Not.Contain(" Item>"));
        }

        /// <summary>
        /// What: a lambda reading an internal instance field of a struct held in a private field is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_LambdaReadingInternalStructField_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaReadingInternalStructField_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.X + 8101;", "_s.X + 8111;"));

            AssertSkippedReasonContains(result, ".ReadField(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "ReadField");
        }

        /// <summary>
        /// What: an async body reading an internal instance field of a struct is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_AsyncBodyReadingInternalStructField_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "AsyncBodyReadingInternalStructField_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.X + 8151;", "_s.X + 8161;"));

            AssertSkippedReasonContains(result, ".ReadFieldAsync(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "ReadFieldAsync");
        }

        /// <summary>
        /// What: a lambda assigning, compound-assigning, and incrementing an internal instance field of a struct is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_LambdaWritingInternalStructField_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaWritingInternalStructField_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.X = 8201;", "_s.X = 8211;"));

            AssertSkippedReasonContains(result, ".WriteField(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "WriteField");
        }

        /// <summary>
        /// What: a lambda setting and reading an internal instance property of a struct (whose setter delegate would write to a copy) is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_LambdaSettingInternalStructProperty_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaSettingInternalStructProperty_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.Value = 8501;", "_s.Value = 8511;"));

            AssertSkippedReasonContains(result, ".Property(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "Property");
        }

        /// <summary>
        /// What: a lambda calling an internal instance method of a struct (a by-value receiver even when the method only reads) is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_LambdaCallingInternalStructMethod_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaCallingInternalStructMethod_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "Compute(8401)", "Compute(8411)"));

            AssertSkippedReasonContains(result, ".InstanceMethod(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "InstanceMethod");
        }

        /// <summary>
        /// What: a lambda calling an internal instance method that mutates the struct (whose write would land on a copy) is Skipped at planning with the struct-member reason and gets no entry,
        /// instead of a shim that fails to bind or writes to a copy.
        /// </summary>
        [Test]
        public async Task Run_LambdaCallingMutatingInternalStructMethod_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaCallingMutatingInternalStructMethod_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "Compute(8801)", "Compute(8811)"));

            AssertSkippedReasonContains(result, ".MutatingMethod(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "MutatingMethod");
        }

        /// <summary>
        /// What: a lambda that only assigns an internal instance field of a struct (the assignment registration, with no read of the field) is Skipped at planning with the struct-member reason and gets no entry.
        /// </summary>
        [Test]
        public async Task Run_LambdaOnlyAssigningInternalStructField_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaOnlyAssigningInternalStructField_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.X = 8221;", "_s.X = 8231;"));

            AssertSkippedReasonContains(result, ".WriteFieldOnly(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "WriteFieldOnly");
        }

        /// <summary>
        /// What: a lambda that only sets an internal instance property of a struct (the property-write registration) is Skipped at planning with the struct-member reason and gets no entry.
        /// </summary>
        [Test]
        public async Task Run_LambdaOnlySettingInternalStructProperty_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaOnlySettingInternalStructProperty_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.Value = 8521;", "_s.Value = 8531;"));

            AssertSkippedReasonContains(result, ".SetPropertyOnly(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "SetPropertyOnly");
        }

        /// <summary>
        /// What: a lambda that only reads an internal instance property of a struct (the property-read registration) is Skipped at planning with the struct-member reason and gets no entry.
        /// </summary>
        [Test]
        public async Task Run_LambdaOnlyReadingInternalStructProperty_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaOnlyReadingInternalStructProperty_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "_s.Value + 8541;", "_s.Value + 8551;"));

            AssertSkippedReasonContains(result, ".ReadPropertyOnly(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "ReadPropertyOnly");
        }

        /// <summary>
        /// What: a lambda in a class nested inside a struct that reads the struct's field-like
        /// event as its backing field is Skipped and gets no entry. The existing field-like event
        /// rule refuses it before the struct-member check is reached, so only the row kind is
        /// pinned here, not its reason text.
        /// </summary>
        [Test]
        public async Task Run_NestedClassLambdaReadingStructEventBackingField_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "NestedClassStructEventRead.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "? 9001 : 9002", "? 9011 : 9002"));

            bool skipped = false;
            foreach (TransformWorkerSkippedDto row in result.Output.skipped ?? Array.Empty<TransformWorkerSkippedDto>())
            {
                skipped |= row.method != null && row.method.Contains("Watcher.Peek(");
            }

            Assert.That(skipped, Is.True, "Expected a Skipped row for Watcher.Peek.");
            AssertNoEntryNamed(result, "Peek");
        }

        /// <summary>
        /// What: a lambda that takes an internal instance method of a struct as a method group is Skipped with the struct-member reason, not the method-group reason that suggests a lambda (which would be refused too).
        /// </summary>
        [Test]
        public async Task Run_LambdaTakingInternalStructMethodGroup_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaTakingInternalStructMethodGroup_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "compute(8451)", "compute(8461)"));

            AssertSkippedReasonContains(result, ".MethodGroup(", StructMemberNoShapeReason);
            Assert.That(SkippedReasonTextOf(result, ".MethodGroup("), Does.Not.Contain("lambda"));
            AssertNoEntryNamed(result, "MethodGroup");
        }

        /// <summary>
        /// What: a lambda deconstructing into an internal instance property of a struct is Skipped with the struct-member reason, not the deconstruction reason that suggests a separate statement (which would be refused too).
        /// </summary>
        [Test]
        public async Task Run_LambdaDeconstructingIntoInternalStructProperty_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaDeconstructingIntoInternalStructProperty_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "(8561, 1)", "(8562, 1)"));

            AssertSkippedReasonContains(result, ".DeconstructProperty(", StructMemberNoShapeReason);
            Assert.That(SkippedReasonTextOf(result, ".DeconstructProperty("), Does.Not.Contain("own statement"));
            AssertNoEntryNamed(result, "DeconstructProperty");
        }

        /// <summary>
        /// What: a lambda incrementing a struct property whose setter is internal is Skipped with the struct-member reason, not the increment reason that suggests '+= 1' (which would be refused too).
        /// </summary>
        [Test]
        public async Task Run_LambdaIncrementingStructPropertyWithInternalSetter_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "LambdaIncrementingStructPropertyWithInternalSetter_IsSkippedWithStructMemberReason.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "return 8571;", "return 8581;"));

            AssertSkippedReasonContains(result, ".IncrementProperty(", StructMemberNoShapeReason);
            Assert.That(SkippedReasonTextOf(result, ".IncrementProperty("), Does.Not.Contain("+= 1"));
            AssertNoEntryNamed(result, "IncrementProperty");
        }

        /// <summary>
        /// What: a lambda in a nested class that declares its own field-like event with the same name
        /// and type as its struct's, reading the struct's event, is Skipped with the struct-member
        /// reason instead of binding a field ref on the struct and failing.
        /// </summary>
        [Test]
        public async Task Run_NestedTwinEventClassReadingStructEvent_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "NestedTwinEventStructEventRead.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "? 9101 : 9102", "? 9111 : 9102"));

            AssertSkippedReasonContains(result, "TwinWatcher.Peek(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "Peek");
        }

        /// <summary>
        /// What: a lambda in that nested class assigning the struct's event as its backing field is
        /// Skipped with the struct-member reason, through the event-assignment registration.
        /// </summary>
        [Test]
        public async Task Run_NestedTwinEventClassAssigningStructEvent_IsSkippedWithStructMemberReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedStructMemberCopyAsync(
                "NestedTwinEventStructEventAssign.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "return 9201;", "return 9211;"));

            AssertSkippedReasonContains(result, "TwinWatcher.Clear(", StructMemberNoShapeReason);
            AssertNoEntryNamed(result, "Clear");
        }

        /// <summary>
        /// What: an edited setter of a struct property is Skipped with the struct-host reason and
        /// emits no entry.
        /// </summary>
        [Test]
        public async Task Run_StructPropertySetterEdited_IsSkippedAsStructHost()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "StructPropertySetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 7007", "value + 7008"));

            AssertSkippedWithCode(result, "set_StructStored", HotReloadWorkerReasonCode.MethodTransformStructHost);
            AssertNoEntryNamed(result, "set_StructStored");
        }

        /// <summary>
        /// What: an edited setter of an explicit interface property emits a set_ entry under the
        /// compiled accessor name and no skip row.
        /// </summary>
        [Test]
        public async Task Run_ExplicitInterfacePropertySetterEdited_EmitsSetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "ExplicitInterfacePropertySetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 9009", "value + 9010"));

            Assert.That(FindEntryNamed(result, ExplicitContractPrefix + "set_Contract"), Is.Not.Null, FormatEntryMethodNames(result.Output.entries));
            Assert.That(Array.Exists(result.Output.skipped, skipped => skipped.method.Contains("set_Contract")), Is.False);
        }

        /// <summary>
        /// What: an edited getter of an explicit interface property emits a get_ entry under the
        /// compiled accessor name and no skip row.
        /// </summary>
        [Test]
        public async Task Run_ExplicitInterfacePropertyGetterEdited_EmitsGetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "ExplicitInterfacePropertyGetterEdited.cs",
                onDisk => ReplaceExplicitContractGetterBody(onDisk));

            Assert.That(FindEntryNamed(result, ExplicitContractPrefix + "get_Contract"), Is.Not.Null, FormatEntryMethodNames(result.Output.entries));
            Assert.That(Array.Exists(result.Output.skipped, skipped => skipped.method.Contains("get_Contract")), Is.False);
        }

        private const string ExplicitContractPrefix =
            "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.IHotReloadPropertySetterExplicitContract.";

        // Why search from the explicit property's header: the getter line appears in several
        // fixtures of that file, and a two-line fragment would depend on the line endings.
        private static string ReplaceExplicitContractGetterBody(string onDisk)
        {
            const string getter = "get { return _stored; }";
            int header = onDisk.IndexOf("int IHotReloadPropertySetterExplicitContract.Contract", StringComparison.Ordinal);
            Assert.That(header, Is.GreaterThanOrEqualTo(0), "Precondition: the explicit property must exist.");
            int index = onDisk.IndexOf(getter, header, StringComparison.Ordinal);
            Assert.That(index, Is.GreaterThan(header), "Precondition: the explicit property must hold its getter.");
            return onDisk.Substring(0, index) + "get { return _stored + 1; }" + onDisk.Substring(index + getter.Length);
        }

        /// <summary>
        /// What: an edited default setter of an interface property emits a set_ entry without a
        /// skip row, the same way an interface default getter does.
        /// </summary>
        [Test]
        public async Task Run_InterfaceDefaultPropertySetterEdited_EmitsSetAccessorEntry()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "InterfaceDefaultPropertySetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 8008", "value + 8009"));

            AssertEmittedWithoutSkip(result, "set_Sink");
        }

        /// <summary>
        /// What: an edited setter that calls through base is Skipped and emits no entry. The reason
        /// code is not checked here because the base-call decision owns it.
        /// </summary>
        [Test]
        public async Task Run_SetterWithBaseAccessEdited_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterWithBaseAccessEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 1111", "value + 1112"));

            Assert.That(
                FormatSkippedMethodNames(result.Output.skipped),
                Does.Contain("HotReloadPropertySetterDerivedFixture.set_Chained"));
            AssertNoEntryNamed(result, "set_Chained");
        }

        /// <summary>
        /// What: a setter whose property type changed since the last compile has no compiled setter
        /// with that parameter type, so it stays Skipped with the accessor reason and emits no entry.
        /// </summary>
        [Test]
        public async Task Run_SetterOfPropertyWhoseTypeChanged_StaysSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "SetterOfPropertyWhoseTypeChanged.cs",
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "public int Widened", "public long Widened"),
                    "value + 1212",
                    "value + 1213"));

            AssertSkippedContains(result, "set_Widened", ExpectedExplicitAccessorSkipReason);
            AssertNoEntryNamed(result, "set_Widened");
        }

        /// <summary>
        /// What: a getter of a property whose type changed since the last compile is Skipped as an
        /// accessor with no matching compiled accessor and emits no entry, because the compiled
        /// getter returns the old type.
        /// </summary>
        [Test]
        public async Task Run_GetterOfPropertyWhoseTypeChanged_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterOfPropertyWhoseTypeChanged.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "public int Widened", "public long Widened"));

            AssertNoEntryNamed(result, "get_Widened");
            AssertSkippedContains(result, "get_Widened", ExpectedExplicitAccessorSkipReason);
        }

        /// <summary>
        /// What: a getter of a property that now returns by reference is Skipped as an accessor with
        /// no matching compiled accessor and emits no entry, because the compiled getter returns by
        /// value under the same type name.
        /// </summary>
        [Test]
        public async Task Run_GetterOfPropertyNowReturningByRef_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterOfPropertyNowReturningByRef.cs",
                onDisk => ReplaceUniqueFragment(
                    ReplaceUniqueFragment(onDisk, "public int GetterOnly", "public ref int GetterOnly"),
                    "return _stored + 4004;",
                    "return ref _stored;"));

            AssertNoEntryNamed(result, "get_GetterOnly");
            AssertSkippedContains(result, "get_GetterOnly", ExpectedExplicitAccessorSkipReason);
        }

        /// <summary>
        /// What: a getter of a property made static since the last compile is Skipped as an accessor
        /// with no matching compiled accessor and emits no entry, because the compiled getter is an
        /// instance method.
        /// </summary>
        [Test]
        public async Task Run_GetterOfPropertyMadeStatic_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GetterOfPropertyMadeStatic.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "public int Widened", "public static int Widened"));

            AssertNoEntryNamed(result, "get_Widened");
            AssertSkippedContains(result, "get_Widened", ExpectedExplicitAccessorSkipReason);
        }

        /// <summary>
        /// What: an edited setter of a generic type's property is Skipped with the generic reason
        /// and emits no entry.
        /// </summary>
        [Test]
        public async Task Run_GenericTypePropertySetterEdited_IsSkippedAsGenericHost()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedSetterCopyAsync(
                "GenericTypePropertySetterEdited.cs",
                onDisk => ReplaceUniqueFragment(onDisk, "value + 1313", "value + 1314"));

            AssertSkippedWithCode(
                result,
                "set_GenericStored",
                HotReloadWorkerReasonCode.MethodTransformGenericMethodOrType);
            AssertNoEntryNamed(result, "set_GenericStored");
        }

        /// <summary>
        /// What: patching Awake itself emits the direct one-shot lifecycle note, including the sentence
        /// that a hot-reloaded caller already runs the patched body.
        /// </summary>
        [Test]
        public async Task Run_WithAwakeMethod_EmitsDirectLifecycleNote()
        {
            string source =
                "using UnityEngine;\n"
                + "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecycleAwakeFixture : MonoBehaviour\n"
                + "{\n"
                + "    private void Awake()\n"
                + "    {\n"
                + "        int x = 1;\n"
                + "        x += 1;\n"
                + "    }\n"
                + "}\n}\n";

            TransformWorkerEntryDto awakeEntry =
                await RunWorkerAndFindEntryAsync(source, "LifecycleAwake.cs", "Awake");
            Assert.That(awakeEntry.lifecycleNote, Is.Not.Null.And.Not.Empty);
            Assert.That(
                awakeEntry.lifecycleNote,
                Does.Contain("Awake is a one-shot lifecycle method"));
            Assert.That(
                awakeEntry.lifecycleNote,
                Does.Contain("A method hot reload added or patched that calls it runs the patched body."));
            Assert.That(awakeEntry.lifecycleNote, Does.Not.Contain(ReEnableNoteFragment));
        }

        // The sentence only an OnEnable / OnDisable note carries: toggling enabled re-runs those two
        // on live objects, and Awake or Start never run again that way.
        private const string ReEnableNoteFragment = "set the component's `enabled` to false and back to true";

        /// <summary>
        /// What: patching OnEnable or OnDisable emits a direct note that tells how to run the patched
        /// body on live objects by toggling enabled, instead of saying only new objects run it.
        /// </summary>
        [TestCase("OnEnable", "_count++;", "_count += 2;")]
        [TestCase("OnDisable", "_count--;", "_count -= 2;")]
        public async Task Run_WithOnEnableOrOnDisable_EmitsDirectNoteThatTogglesEnabled(
            string methodName,
            string originalStatement,
            string editedStatement)
        {
            string source =
                "using UnityEngine;\n"
                + "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "public class HotReloadLifecycleOnEnableFixture : MonoBehaviour\n"
                + "{\n"
                + "    private int _count;\n\n"
                + "    private void OnEnable()\n    {\n        _count++;\n    }\n\n"
                + "    private void OnDisable()\n    {\n        _count--;\n    }\n"
                + "}\n}\n";
            source = source.Replace(originalStatement, editedStatement);

            TransformWorkerEntryDto entry =
                await RunWorkerAndFindEntryAsync(source, "LifecycleOnEnable.cs", methodName);
            Assert.That(entry.lifecycleNote, Does.Contain(methodName + " is a one-shot lifecycle method"));
            Assert.That(entry.lifecycleNote, Does.Contain(ReEnableNoteFragment));
            Assert.That(entry.lifecycleNote, Does.Not.Contain("only for newly created objects"));
        }

        private const string ExpectedUnsupportedMemberKindSkipReason =
            "Constructors, finalizers, operators, and event accessors are skipped; "
            + "run 'uloop compile' to apply these edits.";

        // Keep in sync with OutsideMethodBodyDriftWarningFormat in
        // Packages/src/Editor/FirstPartyTools/HotReload/TransformWorker~/OutsideMethodBodyDriftChecker.cs.
        // That constant lives in the Unity-ignored worker process and is not visible here.
        private const string OutsideMethodBodyDriftWarningFormat =
            "Edits outside method bodies in {0} (fields, initializers, or attributes) since the last compile are not applied by hot reload; run uloop compile to pick them up.";

        /// <summary>
        /// What: editing one instance constructor reports that .ctor as Skipped and omits an
        /// unedited overload in the same type.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_InstanceCtor_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindInstanceCtor.cs",
                "Marker = 11;",
                "Marker = 111;");

            AssertSkippedContains(
                result,
                ".ctor()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, ".ctor(System.Int32)");
        }

        /// <summary>
        /// What: a compiled type with no verified baseline still reports its constructor as
        /// Skipped. The suppression that quiets this row for a type a retained artifact serves
        /// must not reach a type the patch target itself holds, where nothing says the
        /// constructor on disk is the one the loaded assembly already runs.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_CompiledTypeWithoutBaseline_StillSkipsCtor()
        {
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveUnsupportedKindFixturePath(),
                ResolveUnsupportedKindFixtureProjectRelativePath(),
                snapshotSource: null);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertSkippedContains(
                result,
                ".ctor()",
                ExpectedUnsupportedMemberKindSkipReason);
        }

        /// <summary>
        /// What: editing one type's static constructor reports that .cctor as Skipped and omits
        /// an unedited static constructor on a sibling type in the same file.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_StaticCtor_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindStaticCtor.cs",
                "Marker = 21;",
                "Marker = 211;");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindStaticCtorEdited..cctor()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "HotReloadUnsupportedKindStaticCtorUnedited");
        }

        /// <summary>
        /// What: editing one operator reports that operator as Skipped and omits an unedited
        /// operator in the same type.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_Operator_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindOperator.cs",
                "left.Marker = 31;",
                "left.Marker = 311;");

            AssertSkippedContains(
                result,
                "op_Addition",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "op_Subtraction");
        }

        /// <summary>
        /// What: editing one conversion operator reports that conversion as Skipped and omits an
        /// unedited conversion in the same type.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ConversionOperator_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindConversion.cs",
                "value.Marker = 41;",
                "value.Marker = 411;");

            AssertSkippedContains(
                result,
                "op_Implicit",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "op_Explicit");
        }

        /// <summary>
        /// What: editing one explicit event accessor reports only that accessor as Skipped
        /// and omits the unchanged peer plus accessors of an unedited event in the same type.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_EventAccessor_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindEventAccessor.cs",
                "Marker = 51;",
                "Marker = 511;");

            AssertSkippedContains(
                result,
                "add_Edited",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "remove_Edited");
            AssertSkippedDoesNotContain(result, "add_Unedited");
            AssertSkippedDoesNotContain(result, "remove_Unedited");
        }

        /// <summary>
        /// What: editing only the remove accessor of an existing event reports remove_Edited
        /// as Skipped and does not emit an add_Edited row.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_EditedRemoveAccessorOnly_OmitsUnchangedAdd()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindEditedRemoveAccessorOnly.cs",
                "            add { Marker = 51; }\n            remove { }",
                "            add { Marker = 51; }\n            remove { Marker = 0; }");

            AssertSkippedContains(
                result,
                "remove_Edited",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "add_Edited");
        }

        /// <summary>
        /// What: adding a new explicit event with no snapshot peer reports both add_X and
        /// remove_X as Skipped. Existing events stay off the skipped list.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_AddedExplicitEvent_SkipsBothAccessors()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindAddedExplicitEvent.cs",
                "        public event Action Unedited\n"
                + "        {\n"
                + "            add { Marker = 52; }\n"
                + "            remove { }\n"
                + "        }",
                "        public event Action Unedited\n"
                + "        {\n"
                + "            add { Marker = 52; }\n"
                + "            remove { }\n"
                + "        }\n\n"
                + "        public event Action AddedExplicit\n"
                + "        {\n"
                + "            add { Marker = 91; }\n"
                + "            remove { Marker = 92; }\n"
                + "        }");

            AssertSkippedContains(
                result,
                "add_AddedExplicit",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedContains(
                result,
                "remove_AddedExplicit",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "add_Edited");
            AssertSkippedDoesNotContain(result, "remove_Edited");
            AssertSkippedDoesNotContain(result, "add_Unedited");
            AssertSkippedDoesNotContain(result, "remove_Unedited");
        }

        /// <summary>
        /// What: a constructor body-only edit reports the ctor as Skipped and does not emit
        /// the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_InstanceCtorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindInstanceCtorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "Marker = 11;",
                "Marker = 111;");

            AssertSkippedContains(
                result,
                ".ctor()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an operator body-only edit reports the operator as Skipped and does not emit
        /// the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_OperatorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindOperatorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "left.Marker = 31;",
                "left.Marker = 311;");

            AssertSkippedContains(
                result,
                "op_Addition",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: a conversion-operator body-only edit reports the conversion as Skipped and
        /// does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ConversionOperatorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindConversionBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "value.Marker = 41;",
                "value.Marker = 411;");

            AssertSkippedContains(
                result,
                "op_Implicit",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an event-accessor body-only edit reports the edited accessors as Skipped and
        /// does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_EventAccessorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindEventAccessorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "Marker = 51;",
                "Marker = 511;");

            AssertSkippedContains(
                result,
                "add_Edited",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "remove_Edited");
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an expression-bodied constructor body-only edit reports the ctor as Skipped
        /// and does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ExpressionCtorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindExpressionCtorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "Marker = 61;",
                "Marker = 611;");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindExpressionCtorFixture..ctor()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an expression-bodied operator body-only edit reports the operator as Skipped
        /// and does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ExpressionOperatorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindExpressionOperatorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "left.Marker = 71;",
                "left.Marker = 711;");

            AssertSkippedContains(
                result,
                "op_Multiply",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an expression-bodied conversion body-only edit reports the conversion as
        /// Skipped and does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ExpressionConversionBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindExpressionConversionBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "(value.Marker = 81)",
                "(value.Marker = 811)");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindExpressionConversionFixture.op_Implicit",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: an expression-bodied event-accessor body-only edit reports the accessors as
        /// Skipped and does not emit the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ExpressionEventAccessorBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindExpressionEventAccessorBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "Marker = 91;",
                "Marker = 911;");

            AssertSkippedContains(
                result,
                "add_ArrowEdited",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertDoesNotContainOutsideMethodBodyDriftWarning(result, fileName);
        }

        /// <summary>
        /// What: adding a constructor initializer (declaration-only) still emits the
        /// outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_CtorInitializerEdit_EmitsOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindCtorInitializerDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "        public HotReloadUnsupportedKindCtorFixture()\n        {",
                "        public HotReloadUnsupportedKindCtorFixture() : this(0)\n        {");

            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in UnsupportedKindCtorInitializerDrift.cs (constructor: .ctor) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
        }

        /// <summary>
        /// What: adding an attribute to an operator (declaration-only) still emits the
        /// outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_OperatorAttributeEdit_EmitsOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindOperatorAttributeDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "        public static HotReloadUnsupportedKindOperatorFixture operator +(",
                "        [Obsolete]\n        public static HotReloadUnsupportedKindOperatorFixture operator +(");

            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in UnsupportedKindOperatorAttributeDrift.cs (operator: +) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
        }

        /// <summary>
        /// What: adding an attribute to a conversion operator (declaration-only) still emits
        /// the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_ConversionAttributeEdit_EmitsOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindConversionAttributeDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "        public static implicit operator int(HotReloadUnsupportedKindConversionFixture value)",
                "        [Obsolete]\n        public static implicit operator int(HotReloadUnsupportedKindConversionFixture value)");

            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in UnsupportedKindConversionAttributeDrift.cs (conversion: implicit->int) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
        }

        /// <summary>
        /// What: adding an attribute to an event (declaration-only) still emits the
        /// outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_EventAttributeEdit_EmitsOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindEventAttributeDrift.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "        public event Action Edited",
                "        [Obsolete]\n        public event Action Edited");

            Assert.That(
                result.Output.files[0].declarationDriftWarnings,
                Does.Contain(
                    "Edits outside method bodies in UnsupportedKindEventAttributeDrift.cs (event: Edited) since the last compile are not applied by hot reload; run uloop compile to pick them up."));
        }

        /// <summary>
        /// What: adding an instance constructor that is absent from the verified snapshot
        /// reports that .ctor as Skipped with the unsupported-member reason (same path as an
        /// edit) and omits unedited overloads already in the snapshot.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_AddedInstanceCtor_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindAddedInstanceCtor.cs",
                "            Marker = value;\n        }",
                "            Marker = value;\n        }\n\n"
                + "        public HotReloadUnsupportedKindCtorFixture(int a, int b)\n"
                + "        {\n"
                + "            Marker = a + b;\n"
                + "        }");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindCtorFixture..ctor(System.Int32,System.Int32)",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, ".ctor()");
            AssertSkippedDoesNotContain(result, ".ctor(System.Int32)");
        }

        /// <summary>
        /// What: editing one finalizer body reports that Finalize() as Skipped and omits an
        /// unedited finalizer on a sibling type in the same file.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_Finalizer_SkipsEditedOmitsUnedited()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindFinalizer.cs",
                "Marker = 121;",
                "Marker = 1211;");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindFinalizerFixture.Finalize()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, "HotReloadUnsupportedKindUneditedFinalizerFixture.Finalize()");
        }

        /// <summary>
        /// What: a finalizer body-only edit reports the finalizer as Skipped and does not emit
        /// the outside-method-body drift warning.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_FinalizerBodyOnly_DoesNotEmitOutsideBodyWarning()
        {
            const string fileName = "UnsupportedKindFinalizerBodyOnly.cs";
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                fileName,
                "Marker = 121;",
                "Marker = 1211;");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindFinalizerFixture.Finalize()",
                ExpectedUnsupportedMemberKindSkipReason);
            string[] warnings = result.Output.files[0].declarationDriftWarnings ?? Array.Empty<string>();
            Assert.That(
                warnings,
                Has.None.Contain("Edits outside method bodies"),
                "A finalizer body-only edit must not emit any outside-body warning.\n"
                + string.Join("\n", warnings));
        }

        /// <summary>
        /// What: adding a finalizer to a compiled type whose snapshot has none reports that
        /// Finalize() as Skipped with the unsupported-member reason (same path as an edit) and
        /// omits the type's unedited constructors and the unedited finalizers of other types.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_AddedFinalizer_IsSkipped()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindAddedFinalizer.cs",
                "            Marker = value;\n        }",
                "            Marker = value;\n        }\n\n"
                + "        ~HotReloadUnsupportedKindCtorFixture()\n"
                + "        {\n"
                + "            Marker = 0;\n"
                + "        }");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindCtorFixture.Finalize()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedDoesNotContain(result, ".ctor()");
            AssertSkippedDoesNotContain(result, ".ctor(System.Int32)");
            AssertSkippedDoesNotContain(result, "HotReloadUnsupportedKindFinalizerFixture.Finalize()");
            AssertSkippedDoesNotContain(result, "HotReloadUnsupportedKindUneditedFinalizerFixture.Finalize()");
        }

        /// <summary>
        /// What: adding an indexer with a bodied getter and setter to a compiled type reports
        /// both accessors as Skipped with the accessor reason.
        /// </summary>
        [Test]
        public async Task Run_AddedIndexerWithBodies_SkipsEachAccessor()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "UnsupportedKindAddedIndexer.cs",
                "            Marker = value;\n        }",
                "            Marker = value;\n        }\n\n"
                + "        public int this[int index] { get { return index; } set { Marker = value; } }");

            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindCtorFixture.get_Item",
                ExpectedExplicitAccessorSkipReason);
            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindCtorFixture.set_Item",
                ExpectedExplicitAccessorSkipReason);
        }

        /// <summary>
        /// What: a compiled type with no verified baseline still reports its finalizer as
        /// Skipped, the same as a constructor, because nothing says the finalizer on disk is
        /// the one the loaded assembly already runs.
        /// </summary>
        [Test]
        public async Task Run_UnsupportedMemberKind_CompiledTypeWithoutBaseline_StillSkipsFinalizer()
        {
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                ResolveUnsupportedKindFixturePath(),
                ResolveUnsupportedKindFixtureProjectRelativePath(),
                snapshotSource: null);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindFinalizerFixture.Finalize()",
                ExpectedUnsupportedMemberKindSkipReason);
            AssertSkippedContains(
                result,
                "HotReloadUnsupportedKindUneditedFinalizerFixture.Finalize()",
                ExpectedUnsupportedMemberKindSkipReason);
        }

        /// <summary>
        /// What: editing only a local function body emits the parent method as a patch entry,
        /// not Skipped, and does not emit a separate local-function row.
        /// </summary>
        [Test]
        public async Task Run_LocalFunction_EmitsParentMethodOnly()
        {
            TransformWorkerClientResult result = await RunWorkerOnUnsupportedKindEditAsync(
                "LocalFunctionParent.cs",
                "return 41;",
                "return 42;");

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Null);
            Assert.That(
                result.Output.entries.Length,
                Is.EqualTo(1),
                "Local-function body edits must emit exactly one parent-method entry; got: "
                + FormatEntryMethodNames(result.Output.entries)
                + "; skipped="
                + FormatSkippedMethodNames(result.Output.skipped));
            Assert.That(result.Output.entries[0].methodName, Is.EqualTo("Compute"));
            AssertSkippedDoesNotContain(result, "Compute");
            AssertSkippedDoesNotContain(result, "Local");
        }

        /// <summary>
        /// What: in a transplanted body whose lambda reads a private field, only the read inside
        /// the lambda goes through the field accessor; the same field read outside the lambda is
        /// left direct, since the transplanted body runs with visibility checks skipped.
        /// </summary>
        [Test]
        public async Task Rewrite_PrivateFieldReadBesideLambda_RewritesOnlyInsideTheLambda()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedLambdaPrivateAsync(
                "ClosureScopedFieldRead.cs",
                "            int outer = _secret;\n"
                + "            Func<int, bool> pred = v => v < _secret;\n"
                + "            return pred(threshold) ? outer : 0;");

            TransformWorkerEntryDto entry = FindEntryNamed(result, nameof(HotReloadE2EFixture.LambdaPrivate));
            Assert.That(entry.patchKind, Is.EqualTo("transplant"));
            string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
            Assert.That(slice, Does.Contain("__F__secret("), "The lambda's read must use the accessor.\n" + slice);
            Assert.That(
                slice,
                Does.Contain("int outer = __uloopInstance._secret;"),
                "The read outside the lambda must stay direct.\n" + slice);
        }

        /// <summary>
        /// What: a private indexer read outside the lambda no longer refuses the method, because
        /// only the lambda is rewritten and the transplanted outer body may read it directly.
        /// </summary>
        [Test]
        public async Task Run_PrivateIndexerOutsidePrivateLambda_IsTransplanted()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedLambdaPrivateAsync(
                "ClosureScopedIndexer.cs",
                "            int outer = this[0];\n"
                + "            Func<int, bool> pred = v => v < _secret;\n"
                + "            return pred(threshold) ? outer : 0;");

            TransformWorkerEntryDto entry = FindEntryNamed(result, nameof(HotReloadE2EFixture.LambdaPrivate));
            Assert.That(entry.patchKind, Is.EqualTo("transplant"));
            AssertSkippedDoesNotContain(result, nameof(HotReloadE2EFixture.LambdaPrivate));
        }

        /// <summary>
        /// What: a private property '++' outside the lambda still refuses the method, because the
        /// increment check keeps looking at the whole body.
        /// </summary>
        [Test]
        public async Task Skip_PrivatePropertyIncrementOutsidePrivateLambda_KeepsTheIncrementReason()
        {
            TransformWorkerClientResult result = await RunWorkerOnEditedLambdaPrivateAsync(
                "ClosureScopedPropertyIncrement.cs",
                "            HiddenScore++;\n"
                + "            Func<int, bool> pred = v => v < _secret;\n"
                + "            return pred(threshold) ? 1 : 0;");

            TransformWorkerSkippedDto skipped = null;
            foreach (TransformWorkerSkippedDto row in result.Output.skipped)
            {
                if (row.method != null && row.method.Contains("." + nameof(HotReloadE2EFixture.LambdaPrivate) + "("))
                {
                    skipped = row;
                }
            }

            Assert.That(skipped, Is.Not.Null, "Missing skipped row; got: " + FormatSkippedMethodNames(result.Output.skipped));
            string reason = HotReloadWorkerReasonText.Render(skipped.reason);
            Assert.That(
                skipped.reason.code,
                Is.EqualTo(HotReloadWorkerReasonCode.MethodTransformClosureInaccessibleAccess),
                reason);
            Assert.That(skipped.reason.detail, Is.Not.Null, reason);
            Assert.That(
                skipped.reason.detail.code,
                Is.EqualTo(HotReloadWorkerReasonCode.AccessorPropertyIncrementNoShape),
                reason);
        }

        /// <summary>
        /// What: a query expression reading a private field beside a private method-group
        /// subscription is transplanted; only the query's read goes through the accessor and the
        /// method group stays as written.
        /// </summary>
        [Test]
        public async Task Rewrite_PrivateHandlerKeptBesideQuery_RewritesOnlyInsideTheQuery()
        {
            const string compiledBody = "        public void Subscribe()\n        {\n            Pinged += OnPing;\n        }";
            TransformWorkerClientResult result = await RunWorkerOnEditedE2ECopyAsync(
                "ClosureScopedQuery.cs",
                onDisk =>
                {
                    Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: Subscribe body must exist.");
                    return onDisk.Replace(
                        compiledBody,
                        "        public void Subscribe()\n        {\n"
                        + "            Pinged += OnPing;\n"
                        + "            int[] values = { 1, 2 };\n"
                        + "            RaisePing((from value in values where value < _secret select value).Count());\n"
                        + "        }",
                        StringComparison.Ordinal);
                });

            TransformWorkerEntryDto entry = FindEntryNamed(result, nameof(HotReloadE2EFixture.Subscribe));
            Assert.That(entry.patchKind, Is.EqualTo("transplant"));
            string slice = SliceShimMethod(result.Output.shimSource, entry.shimMethodName);
            Assert.That(slice, Does.Contain("__F__secret("), "The query's read must use the accessor.\n" + slice);
            Assert.That(
                Regex.IsMatch(slice, "\\+= (__uloopInstance\\.)?OnPing;"),
                Is.True,
                "The method group outside the query must stay as written.\n" + slice);
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedLambdaPrivateAsync(
            string fileName,
            string editedBody)
        {
            const string compiledBody =
                "            Func<int, bool> pred = v => v < _secret;\n"
                + "            return pred(threshold) ? 1 : 0;";
            return await RunWorkerOnEditedE2ECopyAsync(
                fileName,
                onDisk =>
                {
                    Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: LambdaPrivate body must exist.");
                    return onDisk.Replace(compiledBody, editedBody, StringComparison.Ordinal);
                });
        }

        private static TransformWorkerEntryDto FindEntryNamed(TransformWorkerClientResult result, string methodName)
        {
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == methodName)
                {
                    return entry;
                }
            }

            Assert.Fail(
                "Expected entry for " + methodName + "; got: " + FormatEntryMethodNames(result.Output.entries)
                + "; skipped=" + FormatSkippedMethodNames(result.Output.skipped));
            return null;
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnUnsupportedKindEditAsync(
            string fileName,
            string originalFragment,
            string editedFragment)
        {
            string fixturePath = ResolveUnsupportedKindFixturePath();
            string onDisk = File.ReadAllText(fixturePath);
            string currentSource = onDisk.Replace(
                originalFragment,
                editedFragment,
                StringComparison.Ordinal);
            Assert.That(currentSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, currentSource);
            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveUnsupportedKindFixtureProjectRelativePath(),
                snapshotSource: onDisk);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            return result;
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedE2ECopyAsync(
            string fileName,
            Func<string, string> edit)
        {
            string onDisk = File.ReadAllText(ResolveE2EFixturePath());
            string editedSource = edit(onDisk);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource: onDisk);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            return result;
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedShapeCopyAsync(
            string fileName,
            Func<string, string> edit)
        {
            return await RunWorkerOnEditedFixtureCopyAsync(
                ResolveShapeFixturePath(),
                ResolveShapeFixtureProjectRelativePath(),
                fileName,
                edit);
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedSetterCopyAsync(
            string fileName,
            Func<string, string> edit)
        {
            return await RunWorkerOnEditedFixtureCopyAsync(
                ResolveSetterFixturePath(),
                SetterFixtureProjectRelativePath,
                fileName,
                edit);
        }

        /// <summary>
        /// Writes an edited copy of a fixture under the test-sources directory and runs the worker on
        /// it, with the fixture as it is on disk as the baseline snapshot.
        /// </summary>
        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedFixtureCopyAsync(
            string fixturePath,
            string fixtureProjectRelativePath,
            string fileName,
            Func<string, string> edit)
        {
            string onDisk = File.ReadAllText(fixturePath);
            string editedSource = edit(onDisk);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk), "Precondition: snapshot must differ.");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, editedSource);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                fixtureProjectRelativePath,
                snapshotSource: onDisk);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            return result;
        }

        private const string GenericArgumentFixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadNestedTypeGenericArgumentFixture.cs";

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedGenericArgumentCopyAsync(
            string fileName,
            Func<string, string> edit)
        {
            string fixturePath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", GenericArgumentFixtureProjectRelativePath));
            return await RunWorkerOnEditedFixtureCopyAsync(
                fixturePath,
                GenericArgumentFixtureProjectRelativePath,
                fileName,
                edit);
        }

        private const string StructMemberNoShapeReason =
            "inaccessible instance member of a struct has no accessor rewrite shape.";

        private const string StructMemberFixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadStructMemberAccessorFixture.cs";

        private static async Task<TransformWorkerClientResult> RunWorkerOnEditedStructMemberCopyAsync(
            string fileName,
            Func<string, string> edit)
        {
            string fixturePath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", StructMemberFixtureProjectRelativePath));
            return await RunWorkerOnEditedFixtureCopyAsync(
                fixturePath,
                StructMemberFixtureProjectRelativePath,
                fileName,
                edit);
        }

        // The rendered reason of the first skipped row for the method, or an empty string.
        private static string SkippedReasonTextOf(TransformWorkerClientResult result, string methodFragment)
        {
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped ?? Array.Empty<TransformWorkerSkippedDto>())
            {
                if (skipped.method != null && skipped.method.Contains(methodFragment) && skipped.reason != null)
                {
                    return HotReloadWorkerReasonText.Render(skipped.reason);
                }
            }

            return string.Empty;
        }

        // A skipped row for the method whose rendered reason contains the fragment, so a reason that
        // wraps the struct-member text (for example inside a closure) still matches.
        private static void AssertSkippedReasonContains(
            TransformWorkerClientResult result,
            string methodFragment,
            string reasonFragment)
        {
            StringBuilder seen = new StringBuilder();
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped ?? Array.Empty<TransformWorkerSkippedDto>())
            {
                string rendered = skipped.reason == null ? string.Empty : HotReloadWorkerReasonText.Render(skipped.reason);
                if (skipped.method != null && skipped.method.Contains(methodFragment) && rendered.Contains(reasonFragment))
                {
                    return;
                }

                seen.Append(skipped.method).Append(" :: ").Append(rendered).Append('\n');
            }

            Assert.Fail("Expected a skipped row for " + methodFragment + " containing: " + reasonFragment + "\nSkipped:\n" + seen);
        }

        private static TransformWorkerUnchangedMethodDto FindSetterFixtureUnchangedRowOrNull(
            TransformWorkerClientResult result,
            string methodName)
        {
            if (result.Output.unchangedMethods == null)
            {
                return null;
            }

            foreach (TransformWorkerUnchangedMethodDto unchanged in result.Output.unchangedMethods)
            {
                if (unchanged.methodName == methodName
                    && unchanged.typeMetadataName != null
                    && unchanged.typeMetadataName.EndsWith("." + nameof(HotReloadPropertySetterFixture), StringComparison.Ordinal))
                {
                    return unchanged;
                }
            }

            return null;
        }

        private static bool HasSetterFixtureUnchangedRow(TransformWorkerClientResult result, string methodName)
        {
            return FindSetterFixtureUnchangedRowOrNull(result, methodName) != null;
        }

        private static void AssertNoEntryNamed(TransformWorkerClientResult result, string methodName)
        {
            foreach (TransformWorkerEntryDto entry in result.Output.entries ?? Array.Empty<TransformWorkerEntryDto>())
            {
                Assert.That(
                    entry.methodName,
                    Is.Not.EqualTo(methodName),
                    "Unexpected entry; got: " + FormatEntryMethodNames(result.Output.entries));
            }
        }

        private static void AssertNoEntryFragment(TransformWorkerClientResult result, string methodFragment)
        {
            foreach (TransformWorkerEntryDto entry in result.Output.entries ?? Array.Empty<TransformWorkerEntryDto>())
            {
                Assert.That(
                    entry.methodName,
                    Does.Not.Contain(methodFragment),
                    "Unexpected entry; got: " + FormatEntryMethodNames(result.Output.entries));
            }
        }

        private static void AssertSkippedWithCode(
            TransformWorkerClientResult result,
            string methodFragment,
            HotReloadWorkerReasonCode expectedCode)
        {
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped ?? Array.Empty<TransformWorkerSkippedDto>())
            {
                if (skipped.method == null || !skipped.method.Contains(methodFragment))
                {
                    continue;
                }

                Assert.That(skipped.reason.code, Is.EqualTo(expectedCode), HotReloadWorkerReasonText.Render(skipped.reason));
                return;
            }

            Assert.Fail(
                "Expected a skip containing '" + methodFragment + "'; got: "
                + FormatSkippedMethodNames(result.Output.skipped));
        }

        // The shim method's declaration up to the end of its parameter list, so a Contains check
        // reads the signature and not the body.
        private static string ShimSignatureOf(TransformWorkerClientResult result, string methodName)
        {
            string slice = SliceShimMethod(result.Output.shimSource, FindEntryNamed(result, methodName).shimMethodName);
            return slice.Substring(0, slice.IndexOf(')') + 1);
        }

        private static int LineNumberAt(string source, int index)
        {
            int line = 1;
            for (int position = 0; position < index; position++)
            {
                if (source[position] == '\n')
                {
                    line++;
                }
            }

            return line;
        }

        // Why the uniqueness check: Replace edits every occurrence, and a comment that also landed
        // somewhere else would reach a comparison other than the one the test is about.
        private static string ReplaceUniqueFragment(string source, string fragment, string replacement)
        {
            int index = source.IndexOf(fragment, StringComparison.Ordinal);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "Precondition: the fixture must hold " + fragment);
            Assert.That(
                source.LastIndexOf(fragment, StringComparison.Ordinal),
                Is.EqualTo(index),
                "Precondition: the fixture must hold " + fragment + " exactly once.");
            return source.Replace(fragment, replacement, StringComparison.Ordinal);
        }

        private static void AssertPatchedComputeWithPrivate(TransformWorkerClientResult result)
        {
            bool foundCompute = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == nameof(HotReloadE2EFixture.ComputeWithPrivate))
                {
                    foundCompute = true;
                    break;
                }
            }

            Assert.That(
                foundCompute,
                Is.True,
                "Body edit must still emit a Patched ComputeWithPrivate entry.");
        }

        private static void AssertDoesNotContainOutsideMethodBodyDriftWarning(
            TransformWorkerClientResult result,
            string fileName)
        {
            string expectedWarning = string.Format(OutsideMethodBodyDriftWarningFormat, fileName);
            string[] warnings = result.Output.files[0].declarationDriftWarnings ?? Array.Empty<string>();
            Assert.That(
                warnings,
                Does.Not.Contain(expectedWarning),
                "Body-only unsupported-kind edits must not emit the outside-body warning.\n"
                + string.Join("\n", warnings));
        }

        private static void AssertContainsOutsideMethodBodyDriftWarning(
            TransformWorkerClientResult result,
            string fileName)
        {
            string expectedWarning = string.Format(OutsideMethodBodyDriftWarningFormat, fileName);
            string[] warnings = result.Output.files[0].declarationDriftWarnings ?? Array.Empty<string>();
            Assert.That(
                warnings,
                Does.Contain(expectedWarning),
                "Declaration-only unsupported-kind edits must emit the outside-body warning.\n"
                + string.Join("\n", warnings));
        }

        private static void AssertEmittedWithoutSkip(
            TransformWorkerClientResult result,
            string methodName)
        {
            bool found = false;
            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == methodName)
                {
                    found = true;
                    break;
                }
            }

            Assert.That(found, Is.True, "Expected an entry for '" + methodName + "'.");
            AssertSkippedDoesNotContain(result, methodName);
        }

        private static void AssertSkippedContains(
            TransformWorkerClientResult result,
            string methodFragment,
            string expectedReason)
        {
            Assert.That(result.Output.skipped, Is.Not.Null, "Expected a skipped list from the worker.");
            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
            {
                if (skipped.method != null
                    && skipped.method.Contains(methodFragment)
                    && skipped.reason != null
                    && HotReloadWorkerReasonText.Render(skipped.reason) == expectedReason)
                {
                    return;
                }
            }

            Assert.Fail(
                "Expected skip containing '" + methodFragment + "' with the unsupported-member reason; got: "
                + FormatSkippedMethodNames(result.Output.skipped));
        }

        private static void AssertSkippedDoesNotContain(
            TransformWorkerClientResult result,
            string methodFragment)
        {
            if (result.Output.skipped == null)
            {
                return;
            }

            foreach (TransformWorkerSkippedDto skipped in result.Output.skipped)
            {
                Assert.That(
                    skipped.method,
                    Does.Not.Contain(methodFragment),
                    "Unedited member '" + methodFragment + "' must not appear in skipped; got: "
                    + FormatSkippedMethodNames(result.Output.skipped));
            }
        }

        private static async Task<TransformWorkerEntryDto> RunWorkerAndFindEntryAsync(
            string source,
            string fileName,
            string methodName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string sourcePath = Path.Combine(directory, fileName);
            File.WriteAllText(sourcePath, source);

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                sourcePath,
                HotReloadConstants.TestSourcesRelativeDirectory.Replace('\\', '/') + "/" + fileName);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.entries, Is.Not.Null);

            foreach (TransformWorkerEntryDto entry in result.Output.entries)
            {
                if (entry.methodName == methodName)
                {
                    return entry;
                }
            }

            Assert.Fail(
                "Expected entry for " + methodName + "; got: "
                + FormatEntryMethodNames(result.Output.entries));
            return null;
        }

        private static HashSet<string> CollectEntryKeys(TransformWorkerEntryDto[] entries)
        {
            HashSet<string> keys = new HashSet<string>();
            if (entries == null)
            {
                return keys;
            }

            foreach (TransformWorkerEntryDto entry in entries)
            {
                keys.Add(
                    entry.typeMetadataName + "::" + entry.methodName + "("
                    + string.Join(",", entry.parameterTypeFullNames ?? Array.Empty<string>()) + ")");
            }

            return keys;
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnE2EFixtureAsync(
            string snapshotSource = null)
        {
            return await RunWorkerOnSourceAsync(
                ResolveE2EFixturePath(),
                ResolveE2EFixtureProjectRelativePath(),
                snapshotSource);
        }

        private static async Task<TransformWorkerClientResult> RunWorkerOnSourceAsync(
            string sourcePath,
            string projectRelativePath,
            string snapshotSource = null,
            string[] additionalAssemblySourcePaths = null,
            string[] changedSiblingSourcePaths = null,
            string secondSourcePath = null,
            string secondProjectRelativePath = null,
            string operation = null)
        {
            TransformWorkerInputDto input = BuildInputForSource(
                sourcePath,
                projectRelativePath,
                snapshotSource,
                additionalAssemblySourcePaths,
                changedSiblingSourcePaths,
                secondSourcePath,
                secondProjectRelativePath,
                operation);
            return await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(input, CancellationToken.None);
        }

        /// <summary>
        /// Builds a worker input for the e2e fixture source with this test assembly as the target.
        /// Shared with the resident-worker host tests so they exercise the real worker on the same input.
        /// </summary>
        internal static TransformWorkerInputDto BuildE2EFixtureInput()
        {
            return BuildInputForSource(ResolveE2EFixturePath(), ResolveE2EFixtureProjectRelativePath());
        }

        // Shared with worker tests in other classes that run one edited source against this assembly,
        // or against another test assembly named by targetAssemblyName (for example one that allows
        // unsafe code, which this assembly does not).
        internal static TransformWorkerInputDto BuildInputForSource(
            string sourcePath,
            string projectRelativePath,
            string snapshotSource = null,
            string[] additionalAssemblySourcePaths = null,
            string[] changedSiblingSourcePaths = null,
            string secondSourcePath = null,
            string secondProjectRelativePath = null,
            string operation = null,
            string targetAssemblyName = TestAssemblyName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string targetDllPath = Path.Combine(
                projectRoot,
                "Library",
                "ScriptAssemblies",
                targetAssemblyName + ".dll");
            Assert.That(File.Exists(targetDllPath), Is.True, "Test assembly dll missing: " + targetDllPath);

            UnityEditor.Compilation.Assembly compilationAssembly =
                HotReloadCompilationAssemblies.FindByName(targetAssemblyName);

            Assert.That(compilationAssembly, Is.Not.Null, "CompilationPipeline assembly not found.");

            // Why absolute: the worker process cwd is not the Unity project root, so relative
            // ScriptAssemblies paths from CompilationPipeline become "Reference not found"
            // parseErrors and poison self-snapshot assertions that require parseErrors empty.
            string[] referencePaths = BuildAbsoluteReferencePaths(
                compilationAssembly.allReferences,
                targetDllPath);

            string[] assemblySourcePaths = BuildAbsoluteAssemblySourcePaths(
                compilationAssembly.sourceFiles);
            if (additionalAssemblySourcePaths != null && additionalAssemblySourcePaths.Length > 0)
            {
                List<string> merged = new List<string>(assemblySourcePaths);
                foreach (string additionalPath in additionalAssemblySourcePaths)
                {
                    merged.Add(Path.GetFullPath(additionalPath));
                }

                assemblySourcePaths = merged.ToArray();
            }

            List<TransformWorkerSourceDto> sources = new List<TransformWorkerSourceDto>
            {
                new TransformWorkerSourceDto
                {
                    sourcePath = sourcePath,
                    projectRelativePath = projectRelativePath,
                    snapshotSource = snapshotSource
                }
            };
            if (secondSourcePath != null)
            {
                sources.Add(new TransformWorkerSourceDto
                {
                    sourcePath = secondSourcePath,
                    projectRelativePath = secondProjectRelativePath
                });
            }

            TransformWorkerInputDto input = new TransformWorkerInputDto
            {
                operation = operation,
                sources = sources.ToArray(),
                defines = compilationAssembly.defines ?? System.Array.Empty<string>(),
                referencePaths = referencePaths,
                targetTypesAssemblyPath = targetDllPath,
                assemblySourcePaths = assemblySourcePaths,
                changedSiblingSourcePaths = changedSiblingSourcePaths
            };

            return input;
        }

        /// <summary>
        /// Builds one worker input covering a whole batch of self-snapshot sources. Valid because
        /// every HotReload test source compiles into the same test assembly, which is what the
        /// target dll, references and defines are resolved from.
        /// </summary>
        private static TransformWorkerInputDto BuildInputForSelfSnapshotSources(
            List<SelfSnapshotSource> batchSources)
        {
            TransformWorkerInputDto input = BuildInputForSource(
                batchSources[0].FullPath,
                batchSources[0].ProjectRelativePath,
                batchSources[0].OnDiskText);

            TransformWorkerSourceDto[] sources = new TransformWorkerSourceDto[batchSources.Count];
            for (int index = 0; index < batchSources.Count; index++)
            {
                sources[index] = new TransformWorkerSourceDto
                {
                    sourcePath = batchSources[index].FullPath,
                    projectRelativePath = batchSources[index].ProjectRelativePath,
                    snapshotSource = batchSources[index].OnDiskText
                };
            }

            input.sources = sources;
            return input;
        }

        private static string[] BuildAbsoluteReferencePaths(
            string[] allReferences,
            string targetDllPath)
        {
            List<string> paths = new List<string>();
            if (allReferences != null)
            {
                foreach (string reference in allReferences)
                {
                    if (string.IsNullOrEmpty(reference) || !File.Exists(reference))
                    {
                        continue;
                    }

                    paths.Add(Path.GetFullPath(reference));
                }
            }

            string fullTarget = Path.GetFullPath(targetDllPath);
            bool hasTarget = false;
            foreach (string path in paths)
            {
                if (string.Equals(path, fullTarget, StringComparison.OrdinalIgnoreCase))
                {
                    hasTarget = true;
                    break;
                }
            }

            if (!hasTarget)
            {
                paths.Add(fullTarget);
            }

            return paths.ToArray();
        }

        private static string[] BuildAbsoluteAssemblySourcePaths(string[] sourceFiles)
        {
            if (sourceFiles == null || sourceFiles.Length == 0)
            {
                return Array.Empty<string>();
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string[] paths = new string[sourceFiles.Length];
            for (int index = 0; index < sourceFiles.Length; index++)
            {
                string normalizedRelativePath = sourceFiles[index].Replace('\\', '/');
                string absoluteSourcePath = Path.Combine(
                    projectRoot,
                    normalizedRelativePath.Replace('/', Path.DirectorySeparatorChar));
                paths[index] = Path.GetFullPath(absoluteSourcePath);
            }

            return paths;
        }

        private static bool ContainsTypeDeclaration(string sourceText)
        {
            return sourceText.IndexOf(" class ", StringComparison.Ordinal) >= 0
                || sourceText.IndexOf(" struct ", StringComparison.Ordinal) >= 0
                || sourceText.IndexOf(" interface ", StringComparison.Ordinal) >= 0
                || sourceText.IndexOf(" enum ", StringComparison.Ordinal) >= 0
                || sourceText.IndexOf(" record ", StringComparison.Ordinal) >= 0;
        }

        private static bool IsSelfSnapshotMethodlessTypeAllowListed(string fileName)
        {
            return Array.IndexOf(SelfSnapshotMethodlessTypeAllowList, fileName) >= 0;
        }

        private static string ResolveE2EFixturePath()
        {
            string path = Path.Combine(
                Application.dataPath,
                "Tests",
                "Editor",
                "HotReload",
                "HotReloadE2EFixtures.cs");
            Assert.That(File.Exists(path), Is.True, "E2E fixture source missing: " + path);
            return Path.GetFullPath(path);
        }

        private static string ResolveE2EFixtureProjectRelativePath()
        {
            return "Assets/Tests/Editor/HotReload/HotReloadE2EFixtures.cs";
        }

        private static string ResolveUnsupportedKindFixturePath()
        {
            string path = Path.Combine(
                Application.dataPath,
                "Tests",
                "Editor",
                "HotReload",
                "HotReloadUnsupportedMemberKindFixtures.cs");
            Assert.That(File.Exists(path), Is.True, "Unsupported-kind fixture source missing: " + path);
            return Path.GetFullPath(path);
        }

        private static string ResolveUnsupportedKindFixtureProjectRelativePath()
        {
            return "Assets/Tests/Editor/HotReload/HotReloadUnsupportedMemberKindFixtures.cs";
        }

        private static string ResolveShapeFixturePath()
        {
            string path = Path.Combine(
                Application.dataPath,
                "Tests",
                "Editor",
                "HotReload",
                "HotReloadShapeFixtures.cs");
            Assert.That(File.Exists(path), Is.True, "Shape fixture source missing: " + path);
            return Path.GetFullPath(path);
        }

        private static string ResolveShapeFixtureProjectRelativePath()
        {
            return "Assets/Tests/Editor/HotReload/HotReloadShapeFixtures.cs";
        }

        private const string SetterFixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadPropertySetterFixtures.cs";

        private static string ResolveSetterFixturePath()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", SetterFixtureProjectRelativePath));
            Assert.That(File.Exists(path), Is.True, "Setter fixture source missing: " + path);
            return path;
        }

        private static int FindLineNumberContaining(string source, string fragment)
        {
            string[] lines = source.Replace("\r\n", "\n").Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                if (lines[index].Contains(fragment))
                {
                    return index + 1;
                }
            }

            return -1;
        }

        private static string FormatEntryMethodNames(TransformWorkerEntryDto[] entries)
        {
            if (entries == null || entries.Length == 0)
            {
                return "(none)";
            }

            List<string> names = new List<string>(entries.Length);
            foreach (TransformWorkerEntryDto entry in entries)
            {
                names.Add(entry.methodName);
            }

            return string.Join(", ", names);
        }

        private static string FormatSkippedMethodNames(TransformWorkerSkippedDto[] skipped)
        {
            if (skipped == null || skipped.Length == 0)
            {
                return "(none)";
            }

            List<string> names = new List<string>(skipped.Length);
            foreach (TransformWorkerSkippedDto entry in skipped)
            {
                names.Add(entry.method);
            }

            return string.Join(", ", names);
        }

        /// <summary>
        /// What: worker System.Text.Json may omit null nested arrays while Unity Newtonsoft
        /// deserializes omitted fields as null; empty arrays round-trip as empty. Client coalesce
        /// must turn both into non-null empty arrays so later readers never see null.
        /// </summary>
        [Test]
        public void Deserialize_RemovedMembersAndCalledAddedMethodKeys_NullAndEmptyRoundTrip()
        {
            string omittedJson =
                "{\"shimSource\":\"\",\"entries\":[{\"methodName\":\"Caller\"}],\"skipped\":[],"
                + "\"parseErrors\":[],\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\"}]}";
            TransformWorkerOutputDto omitted =
                JsonConvert.DeserializeObject<TransformWorkerOutputDto>(omittedJson);
            Assert.That(omitted.files[0].removedMembers, Is.Null, "Omitted removedMembers must deserialize as null.");
            Assert.That(omitted.files[0].addedFieldNames, Is.Null, "Omitted addedFieldNames must deserialize as null.");
            Assert.That(omitted.files[0].addedConstNames, Is.Null, "Omitted addedConstNames must deserialize as null.");
            Assert.That(
                omitted.files[0].addedEnumMemberNames,
                Is.Null,
                "Omitted addedEnumMemberNames must deserialize as null.");
            Assert.That(
                omitted.entries[0].calledAddedMethodKeys,
                Is.Null,
                "Omitted calledAddedMethodKeys must deserialize as null.");

            CreateOutputInterpreter().CoalesceOutput(omitted);
            Assert.That(omitted.files[0].removedMembers, Is.Not.Null);
            Assert.That(omitted.files[0].removedMembers, Is.Empty);
            Assert.That(omitted.files[0].removedMethodSignatures, Is.Not.Null);
            Assert.That(omitted.files[0].removedMethodSignatures, Is.Empty);
            Assert.That(omitted.files[0].addedFieldNames, Is.Not.Null);
            Assert.That(omitted.files[0].addedFieldNames, Is.Empty);
            Assert.That(omitted.files[0].addedConstNames, Is.Not.Null);
            Assert.That(omitted.files[0].addedConstNames, Is.Empty);
            Assert.That(omitted.files[0].addedEnumMemberNames, Is.Not.Null);
            Assert.That(omitted.files[0].addedEnumMemberNames, Is.Empty);
            string nullNamesJson =
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\","
                + "\"addedFieldNames\":null}]}";
            TransformWorkerOutputDto nullNames =
                JsonConvert.DeserializeObject<TransformWorkerOutputDto>(nullNamesJson);
            Assert.That(nullNames.files[0].addedFieldNames, Is.Null);
            CreateOutputInterpreter().CoalesceOutput(nullNames);
            Assert.That(nullNames.files[0].addedFieldNames, Is.Not.Null);
            Assert.That(nullNames.files[0].addedFieldNames, Is.Empty);
            Assert.That(omitted.entries[0].calledAddedMethodKeys, Is.Not.Null);
            Assert.That(omitted.entries[0].calledAddedMethodKeys, Is.Empty);
            Assert.That(omitted.files[0].declarationDriftWarnings, Is.Not.Null);
            Assert.That(omitted.siblingConstDriftWarnings, Is.Not.Null);
            Assert.That(omitted.unchangedMethods, Is.Not.Null);
            Assert.That(omitted.parseErrors, Is.Not.Null);
            Assert.That(omitted.skipped, Is.Not.Null);
            Assert.That(omitted.entries[0].parameterTypeFullNames, Is.Not.Null);
            Assert.That(omitted.shimSource, Is.Not.Null);

            string emptyJson =
                "{\"shimSource\":\"\",\"entries\":[{\"methodName\":\"Caller\",\"calledAddedMethodKeys\":[]}],"
                + "\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\",\"removedMembers\":[]}]}";
            TransformWorkerOutputDto empty = JsonConvert.DeserializeObject<TransformWorkerOutputDto>(emptyJson);
            Assert.That(empty.files[0].removedMembers, Is.Not.Null);
            Assert.That(empty.files[0].removedMembers.Length, Is.EqualTo(0));
            Assert.That(empty.entries[0].calledAddedMethodKeys, Is.Not.Null);
            Assert.That(empty.entries[0].calledAddedMethodKeys.Length, Is.EqualTo(0));

            string nestedJson =
                "{\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\","
                + "\"removedMembers\":[{\"kind\":\"method\",\"name\":\"Gone\"}]}],"
                + "\"entries\":[{\"methodName\":\"Caller\",\"calledAddedMethodKeys\":[\"T::Added()\"]}]}";
            TransformWorkerOutputDto nested = JsonConvert.DeserializeObject<TransformWorkerOutputDto>(nestedJson);
            Assert.That(nested.files[0].removedMembers.Length, Is.EqualTo(1));
            Assert.That(nested.files[0].removedMembers[0].kind, Is.EqualTo("method"));
            Assert.That(nested.files[0].removedMembers[0].name, Is.EqualTo("Gone"));
            Assert.That(nested.entries[0].calledAddedMethodKeys, Is.EqualTo(new[] { "T::Added()" }));
        }

        /// <summary>
        /// What: a run whose sources repeat one projectRelativePath is a run-level failure, so
        /// the client reports it as a failed result instead of a success with ambiguous rows.
        /// </summary>
        [Test]
        public async Task BootstrapAndRun_TwoSourcesOfTheSameFile_FailsWithRunLevelError()
        {
            string fixturePath = ResolveE2EFixturePath();
            string fixtureProjectRelativePath = ResolveE2EFixtureProjectRelativePath();

            TransformWorkerClientResult result = await RunWorkerOnSourceAsync(
                fixturePath,
                fixtureProjectRelativePath,
                secondSourcePath: fixturePath,
                secondProjectRelativePath: fixtureProjectRelativePath);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("repeat a projectRelativePath"));
        }

        /// <summary>
        /// What: an omitted files array coalesces to empty, and every array and the sha256 string
        /// omitted inside one files entry coalesces to non-null, so per-file readers never see null.
        /// </summary>
        [Test]
        public void CoalesceOutput_OmittedFilesAndPerFileFields_BecomeNonNull()
        {
            TransformWorkerOutputDto withoutFiles =
                JsonConvert.DeserializeObject<TransformWorkerOutputDto>("{\"shimSource\":\"\"}");
            Assert.That(withoutFiles.files, Is.Null, "Omitted files must deserialize as null.");
            CreateOutputInterpreter().CoalesceOutput(withoutFiles);
            Assert.That(withoutFiles.files, Is.Not.Null);
            Assert.That(withoutFiles.files, Is.Empty);

            TransformWorkerOutputDto withBareFile = JsonConvert.DeserializeObject<TransformWorkerOutputDto>(
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\"}]}");
            Assert.That(withBareFile.files[0].sourceContentSha256, Is.Null);
            CreateOutputInterpreter().CoalesceOutput(withBareFile);
            TransformWorkerFileOutputDto coalesced = withBareFile.files[0];
            Assert.That(coalesced.projectRelativePath, Is.EqualTo("Assets/Edited.cs"));
            Assert.That(coalesced.sourceContentSha256, Is.EqualTo(string.Empty));
            Assert.That(coalesced.parseErrors, Is.Not.Null);
            Assert.That(coalesced.parseErrors, Is.Empty);
            Assert.That(coalesced.declarationDriftWarnings, Is.Not.Null);
            Assert.That(coalesced.declarationDriftWarnings, Is.Empty);
            Assert.That(coalesced.removedMembers, Is.Not.Null);
            Assert.That(coalesced.removedMembers, Is.Empty);
            Assert.That(coalesced.removedMethodSignatures, Is.Not.Null);
            Assert.That(coalesced.removedMethodSignatures, Is.Empty);
            Assert.That(coalesced.addedFieldNames, Is.Not.Null);
            Assert.That(coalesced.addedFieldNames, Is.Empty);
            Assert.That(coalesced.addedConstNames, Is.Not.Null);
            Assert.That(coalesced.addedConstNames, Is.Empty);
            Assert.That(coalesced.addedEnumMemberNames, Is.Not.Null);
            Assert.That(coalesced.addedEnumMemberNames, Is.Empty);
            Assert.That(coalesced.baselineDisabledByDuplicateKeys, Is.False);
        }

        /// <summary>
        /// Verifies that a success-shaped preparation response with omitted mandatory artifacts
        /// is rejected before optional transform fields are coalesced.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareArtifactsOmitted_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();

            // The omission has to be judged before coalescing turns it into an empty array, so
            // the payload enters as JSON through the same entry point the process path uses.
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\"}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("introducedTypes"));
        }

        /// <summary>
        /// Verifies that a preparation request without a target assembly name is rejected at the
        /// client boundary rather than producing descriptors with an unattributable identity.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareInputWithoutAssemblyName_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            input.targetAssemblyName = string.Empty;

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                CreateMatchingPreparationOutputJson(string.Empty, "mvid"));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("target assembly"));
        }

        /// <summary>
        /// Verifies that a preparation request without a target module version id is rejected at
        /// the client boundary, independently of the assembly name being present.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareInputWithoutAssemblyMvid_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            input.targetAssemblyMvid = string.Empty;

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                CreateMatchingPreparationOutputJson("Assembly", string.Empty));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("module version id"));
        }

        /// <summary>
        /// Verifies that preparation rejects a descriptor whose owner does not match the input
        /// source even when its compiled identity is otherwise correct.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorOwnerMismatch_ReturnsFailure()
        {
            TransformWorkerInputDto input = new TransformWorkerInputDto
            {
                operation = "prepareIntroducedTypes",
                targetAssemblyName = "Assembly",
                targetAssemblyMvid = "mvid",
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Edited.cs" }
                }
            };
            TransformWorkerOutputDto output = new TransformWorkerOutputDto
            {
                files = new[]
                {
                    new TransformWorkerFileOutputDto
                    {
                        projectRelativePath = "Assets/Edited.cs",
                        introducedTypes = new[]
                        {
                            new TransformWorkerIntroducedTypeDto
                            {
                                originalAssemblyName = "Assembly",
                                originalAssemblyMvid = "mvid",
                                metadataName = "Example.Introduced",
                                ownerProjectRelativePath = "Assets/Other.cs",
                                declarationFingerprint = "fingerprint",
                                source = "public class Introduced { }"
                            }
                        },
                        introducedTypeDiagnostics = Array.Empty<TransformWorkerReasonDto>()
                    }
                }
            };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("owner"));
        }

        /// <summary>
        /// Verifies that preparation rejects a null introduced-type diagnostic, which would
        /// otherwise reach the renderer and be reported to the user as no sentence at all.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareNullIntroducedTypeDiagnostic_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(
                BuildPrepareInputForDiagnostics(),
                BuildPrepareOutputWithDiagnostics(new TransformWorkerReasonDto[] { null }));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("null introduced-type diagnostic"));
        }

        /// <summary>
        /// Verifies that preparation rejects a changed-introduced-type diagnostic that names no
        /// type, because the Editor reads that name straight out of the diagnostic's arguments.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareChangedDiagnosticWithoutTypeName_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(
                BuildPrepareInputForDiagnostics(),
                BuildPrepareOutputWithDiagnostics(new[]
                {
                    new TransformWorkerReasonDto
                    {
                        code = HotReloadWorkerReasonCode.IntroducedTypeChanged
                    }
                }));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("changed introduced-type diagnostic"));
        }

        /// <summary>
        /// Verifies that a skipped row carrying no reason is rejected, because the Editor words
        /// the sentence from the reason code and would otherwise report a skip with no
        /// explanation at all.
        /// </summary>
        [Test]
        public void InterpretOutputJson_SkippedRowWithoutReason_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                BuildSingleSourceInput(),
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/One.cs\"}],"
                + "\"skipped\":[{\"method\":\"Host.Skipped()\"}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("must carry the reason"));
        }

        /// <summary>
        /// Verifies that a null skipped row is rejected rather than reaching the code that reads
        /// the row's reason.
        /// </summary>
        [Test]
        public void InterpretOutputJson_NullSkippedRow_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                BuildSingleSourceInput(),
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/One.cs\"}],"
                + "\"skipped\":[null]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("null skipped row"));
        }

        /// <summary>
        /// Verifies that a patched row naming its home assembly as an empty string is rejected,
        /// because an absent name means the edited file's own assembly and the row would
        /// otherwise patch that assembly instead of the retained one it meant to name.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PatchedRowWithBlankHomeAssembly_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                BuildSingleSourceInput(),
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/One.cs\"}],"
                + "\"entries\":[{\"sourceProjectRelativePath\":\"Assets/One.cs\","
                + "\"typeMetadataName\":\"Host\",\"methodName\":\"Run\",\"homeAssemblyName\":\"\"}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("name the assembly it is patched in"));
        }

        /// <summary>
        /// Verifies that an unchanged-method row naming its home assembly as an empty string is
        /// rejected for the same reason a patched row is: the revert would look the method up in
        /// the edited file's own assembly rather than the one serving its type.
        /// </summary>
        [Test]
        public void InterpretOutputJson_UnchangedRowWithBlankHomeAssembly_ReturnsFailure()
        {
            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                BuildSingleSourceInput(),
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/One.cs\"}],"
                + "\"unchangedMethods\":[{\"sourceProjectRelativePath\":\"Assets/One.cs\","
                + "\"typeMetadataName\":\"Host\",\"methodName\":\"Run\",\"homeAssemblyName\":\"  \"}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("name the assembly its type is served from"));
        }

        private static TransformWorkerInputDto BuildSingleSourceInput()
        {
            return new TransformWorkerInputDto
            {
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/One.cs" }
                }
            };
        }

        private static TransformWorkerInputDto BuildPrepareInputForDiagnostics()
        {
            return new TransformWorkerInputDto
            {
                operation = "prepareIntroducedTypes",
                targetAssemblyName = "Assembly",
                targetAssemblyMvid = "mvid",
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Edited.cs" }
                }
            };
        }

        private static TransformWorkerOutputDto BuildPrepareOutputWithDiagnostics(
            TransformWorkerReasonDto[] diagnostics)
        {
            return new TransformWorkerOutputDto
            {
                files = new[]
                {
                    new TransformWorkerFileOutputDto
                    {
                        projectRelativePath = "Assets/Edited.cs",
                        introducedTypes = Array.Empty<TransformWorkerIntroducedTypeDto>(),
                        introducedTypeDiagnostics = diagnostics,
                        introducedTypeReuses = Array.Empty<TransformWorkerIntroducedTypeReuseDto>()
                    }
                }
            };
        }

        /// <summary>
        /// Verifies that preparation rejects a descriptor with a mismatched assembly name when
        /// its owner and assembly MVID match the input row.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorAssemblyNameMismatch_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "OtherAssembly",
                "mvid",
                "Assets/Edited.cs");

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("assembly identity"));
        }

        /// <summary>
        /// Verifies that preparation rejects a descriptor with a mismatched assembly MVID when
        /// its owner and assembly name match the input row.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorAssemblyMvidMismatch_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "other-mvid",
                "Assets/Edited.cs");

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("assembly identity"));
        }

        /// <summary>
        /// Verifies that preparation accepts a descriptor when its owner and complete assembly
        /// identity match the input row.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorMatchingOwnerAndIdentity_ReturnsSuccess()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
        }

        /// <summary>
        /// Verifies that preparation rejects a descriptor listing a blank stubbed method key, which
        /// no entry of the run could ever match.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorBlankStubbedMethodKey_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutputWithStubbedKeys(
                new[] { "Example.Introduced::Run()", " " });

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("stubbedMethodKeys"));
        }

        /// <summary>
        /// Verifies that preparation rejects a descriptor listing one stubbed method key twice,
        /// which would let one patch count for two stubs.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorRepeatedStubbedMethodKey_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutputWithStubbedKeys(
                new[] { "Example.Introduced::Run()", "Example.Introduced::Run()" });

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("stubbedMethodKeys"));
        }

        /// <summary>
        /// Verifies that preparation accepts a descriptor whose stubbed method keys are distinct
        /// and hands them on unchanged.
        /// </summary>
        [Test]
        public void InterpretOutput_PrepareDescriptorDistinctStubbedMethodKeys_ReturnsSuccess()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            string[] keys = { "Example.Introduced::Run()", "Example.Introduced::get_Value()" };
            TransformWorkerOutputDto output = CreatePreparationValidationOutputWithStubbedKeys(keys);

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutput(input, output);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.Output.files[0].introducedTypes[0].stubbedMethodKeys, Is.EqualTo(keys));
        }

        /// <summary>
        /// Verifies that JSON containing a null preparation descriptor is rejected before a
        /// success-shaped response can reach artifact preparation.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareNullDescriptorJson_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                "{\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\",\"introducedTypes\":[null],\"introducedTypeDiagnostics\":[]}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("null introduced type"));
        }

        /// <summary>
        /// Verifies that a success-shaped preparation response omitting the reuse rows is rejected,
        /// because an omitted list is indistinguishable from a run that reused nothing and would
        /// make a reload report a type it bound from an active artifact as introduced by nobody.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareReusesOmitted_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                "{\"shimSource\":\"\",\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\","
                + "\"introducedTypes\":[],\"introducedTypeDiagnostics\":[]}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("introducedTypeReuses"));
        }

        /// <summary>
        /// Verifies that a null reuse row is rejected before a success-shaped response can reach
        /// the group, because a null row carries no type to attribute the reuse to.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareNullReuseRowJson_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                "{\"files\":[{\"projectRelativePath\":\"Assets/Edited.cs\",\"introducedTypes\":[],"
                + "\"introducedTypeDiagnostics\":[],\"introducedTypeReuses\":[null]}]}");

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("null introduced type reuse"));
        }

        /// <summary>
        /// Verifies that a reuse row without a metadata name is rejected, because the name is what
        /// the reload reports the reuse under.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareReuseWithoutMetadataName_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypeReuses = new[]
            {
                new TransformWorkerIntroducedTypeReuseDto
                {
                    metadataName = string.Empty,
                    originalAssemblyName = "Assembly",
                    originalAssemblyMvid = "mvid"
                }
            };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                JsonConvert.SerializeObject(output));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("name the type it bound"));
        }

        /// <summary>
        /// Verifies that a reuse row attributed to another assembly generation is rejected, so a
        /// reload cannot report a reuse of a type that belongs to a generation it does not target.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareReuseIdentityMismatch_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypeReuses = new[]
            {
                new TransformWorkerIntroducedTypeReuseDto
                {
                    metadataName = "Example.Introduced",
                    originalAssemblyName = "Assembly",
                    originalAssemblyMvid = "another-mvid"
                }
            };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                JsonConvert.SerializeObject(output));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("identity"));
        }

        /// <summary>
        /// Verifies that a reuse of a type no retained artifact of the run holds is rejected, so a
        /// reload cannot report a binding against an assembly this domain never retained.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareReuseOfATypeNoArtifactHolds_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInputWithRetainedType();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypeReuses = new[]
            {
                new TransformWorkerIntroducedTypeReuseDto
                {
                    metadataName = "Example.NeverRetained",
                    originalAssemblyName = "Assembly",
                    originalAssemblyMvid = "mvid"
                }
            };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                JsonConvert.SerializeObject(output));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("retained"));
        }

        /// <summary>
        /// Verifies that the same reuse reported twice is rejected, because each row becomes its
        /// own response row and the reader would be told one declaration was bound twice.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareRepeatsTheSameReuse_ReturnsFailure()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInputWithRetainedType();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypeReuses = new[]
            {
                CreateRetainedTypeReuse(),
                CreateRetainedTypeReuse()
            };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                JsonConvert.SerializeObject(output));

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("more than once"));
        }

        /// <summary>
        /// Verifies that a reuse of a type a retained artifact of the run does hold is accepted, so
        /// the fail-closed check above does not refuse the case it exists to allow.
        /// </summary>
        [Test]
        public void InterpretOutputJson_PrepareReuseOfARetainedType_Succeeds()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInputWithRetainedType();
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypeReuses = new[] { CreateRetainedTypeReuse() };

            TransformWorkerClientResult result = CreateOutputInterpreter().InterpretOutputJson(
                input,
                JsonConvert.SerializeObject(output));

            Assert.That(result.Success, Is.True, result.ErrorMessage);
        }

        private static TransformWorkerIntroducedTypeReuseDto CreateRetainedTypeReuse()
        {
            return new TransformWorkerIntroducedTypeReuseDto
            {
                metadataName = "Example.Retained",
                originalAssemblyName = "Assembly",
                originalAssemblyMvid = "mvid"
            };
        }

        private static TransformWorkerInputDto CreatePreparationValidationInputWithRetainedType()
        {
            TransformWorkerInputDto input = CreatePreparationValidationInput();
            input.introducedTypeArtifacts = new[]
            {
                new TransformWorkerIntroducedTypeArtifactDto
                {
                    assemblyFullName = "Artifact, Version=1.0.0.0",
                    referencePath = "Artifact.dll",
                    types = new[]
                    {
                        new TransformWorkerIntroducedTypeArtifactTypeDto
                        {
                            metadataName = "Example.Retained",
                            originalAssemblyName = "Assembly",
                            originalAssemblyMvid = "mvid",
                            ownerProjectRelativePath = "Assets/Edited.cs",
                            declarationFingerprint = "fingerprint"
                        }
                    }
                }
            };
            return input;
        }

        private static TransformWorkerOutputInterpreter CreateOutputInterpreter()
        {
            return new TransformWorkerOutputInterpreter(
                new TransformWorkerOutputValidator(),
                new TransformWorkerCompiledTypeFileCompleter(
                    new FixedPackageRootCapture(Array.Empty<ScriptPackageRoot>())));
        }

        private static string CreateMatchingPreparationOutputJson(string assemblyName, string assemblyMvid)
        {
            return JsonConvert.SerializeObject(
                CreatePreparationValidationOutput(assemblyName, assemblyMvid, "Assets/Edited.cs"));
        }

        /// <summary>
        /// What: a retained-artifact record without the owner and fingerprint the worker needs to
        /// re-verify it is refused before the worker runs, because such a record still builds a
        /// valid mapping and would silently bind the retained type back to its source.
        /// </summary>
        [Test]
        public async Task RunAsync_ArtifactTypeWithoutOwner_IsRejectedBeforeTheWorkerRuns()
        {
            TransformWorkerInputDto input = CreateArtifactValidationInput();
            input.introducedTypeArtifacts[0].types[0].ownerProjectRelativePath = string.Empty;

            TransformWorkerClientResult result = await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(
                input,
                CancellationToken.None);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("owner"));
        }

        /// <summary>
        /// What: two retained artifacts claiming one assembly identity are refused, because both
        /// would enter the compilation under that identity and one of them would resolve to
        /// nothing, turning a sound artifact into an untrusted one.
        /// </summary>
        [Test]
        public async Task RunAsync_TwoArtifactsClaimingOneAssembly_IsRejected()
        {
            TransformWorkerInputDto input = CreateArtifactValidationInput();
            input.introducedTypeArtifacts = new[]
            {
                input.introducedTypeArtifacts[0],
                CreateArtifactValidationInput().introducedTypeArtifacts[0]
            };

            TransformWorkerClientResult result = await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(
                input,
                CancellationToken.None);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("assembly identity"));
        }

        /// <summary>
        /// What: one artifact listing a type twice is refused, so no run depends on which of the
        /// two records the worker happened to read first.
        /// </summary>
        [Test]
        public async Task RunAsync_ArtifactListingOneTypeTwice_IsRejected()
        {
            TransformWorkerInputDto input = CreateArtifactValidationInput();
            TransformWorkerIntroducedTypeArtifactDto artifact = input.introducedTypeArtifacts[0];
            artifact.types = new[] { artifact.types[0], artifact.types[0] };

            TransformWorkerClientResult result = await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(
                input,
                CancellationToken.None);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("more than once"));
        }

        /// <summary>
        /// What: a run that carries retained artifacts but names no target assembly is refused,
        /// because the identity the records normalize back to is the one this run targets.
        /// </summary>
        [Test]
        public async Task RunAsync_ArtifactsWithoutTargetIdentity_IsRejected()
        {
            TransformWorkerInputDto input = CreateArtifactValidationInput();
            input.targetAssemblyMvid = string.Empty;

            TransformWorkerClientResult result = await HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync(
                input,
                CancellationToken.None);

            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("module version id"));
        }

        private static TransformWorkerInputDto CreateArtifactValidationInput()
        {
            return new TransformWorkerInputDto
            {
                targetAssemblyName = "Assembly",
                targetAssemblyMvid = "mvid",
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Edited.cs" }
                },
                introducedTypeArtifacts = new[]
                {
                    new TransformWorkerIntroducedTypeArtifactDto
                    {
                        assemblyFullName = "Artifact, Version=1.0.0.0",
                        referencePath = "Artifact.dll",
                        types = new[]
                        {
                            new TransformWorkerIntroducedTypeArtifactTypeDto
                            {
                                metadataName = "Example.Retained",
                                originalAssemblyName = "Assembly",
                                originalAssemblyMvid = "mvid",
                                ownerProjectRelativePath = "Assets/Edited.cs",
                                declarationFingerprint = "fingerprint"
                            }
                        }
                    }
                }
            };
        }

        private static TransformWorkerInputDto CreatePreparationValidationInput()
        {
            return new TransformWorkerInputDto
            {
                operation = "prepareIntroducedTypes",
                targetAssemblyName = "Assembly",
                targetAssemblyMvid = "mvid",
                sources = new[]
                {
                    new TransformWorkerSourceDto { projectRelativePath = "Assets/Edited.cs" }
                }
            };
        }

        private static TransformWorkerOutputDto CreatePreparationValidationOutput(
            string assemblyName,
            string assemblyMvid,
            string ownerProjectRelativePath)
        {
            return new TransformWorkerOutputDto
            {
                files = new[]
                {
                    new TransformWorkerFileOutputDto
                    {
                        projectRelativePath = "Assets/Edited.cs",
                        introducedTypes = new[]
                        {
                            new TransformWorkerIntroducedTypeDto
                            {
                                originalAssemblyName = assemblyName,
                                originalAssemblyMvid = assemblyMvid,
                                metadataName = "Example.Introduced",
                                ownerProjectRelativePath = ownerProjectRelativePath,
                                declarationFingerprint = "fingerprint",
                                source = "public class Introduced { }"
                            }
                        },
                        introducedTypeDiagnostics = Array.Empty<TransformWorkerReasonDto>(),
                        introducedTypeReuses = Array.Empty<TransformWorkerIntroducedTypeReuseDto>()
                    }
                }
            };
        }

        private static TransformWorkerOutputDto CreatePreparationValidationOutputWithStubbedKeys(
            string[] stubbedMethodKeys)
        {
            TransformWorkerOutputDto output = CreatePreparationValidationOutput(
                "Assembly",
                "mvid",
                "Assets/Edited.cs");
            output.files[0].introducedTypes[0].stubbedMethodKeys = stubbedMethodKeys;
            return output;
        }
    }
}
