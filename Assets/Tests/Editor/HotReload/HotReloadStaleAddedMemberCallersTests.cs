using System;
using System.Collections.Generic;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Pure coverage for the run-level warnings about calls that earlier reloads left running into
    /// added members no generation registers any more, or registers from later content: which calls
    /// they name, and on which runs.
    /// </summary>
    public class HotReloadStaleAddedMemberCallersTests
    {
        private const string CallerPath = "Assets/Caller.cs";
        private const string HostPath = "Assets/Host.cs";
        private const string CallerLabel = "Ns.Caller.Call()";
        private const string RetiredLabel = "Ns.Host.Bar(System.Int32)";

        /// <summary>
        /// What: a call into an added member no generation registers is named as "caller calls
        /// member" in the one warning of a run that touched both files.
        /// </summary>
        [Test]
        public void Describe_CallIntoAnUnregisteredMember_NamesThePair()
        {
            IReadOnlyList<string> warnings = new HotReloadStaleAddedMemberCallers().Describe(
                new[] { CreateCall(CallerLabel, RetiredLabel) },
                Array.Empty<HotReloadAddedMemberInfo>(),
                new[] { CallerPath, HostPath },
                callee => true);

            Assert.That(
                warnings,
                Is.EqualTo(new[]
                {
                    string.Format(
                        HotReloadStaleAddedMemberCallers.IntoRetiredMembersFormat,
                        CallerLabel + " calls " + RetiredLabel)
                }));
        }

        /// <summary>
        /// What: a call into a member some generation still registers under that label is not
        /// reported, whichever file registers it now, unless the file that declared it was applied with
        /// other content since.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Describe_CallIntoARegisteredMember_NamesItOnlyWhenItsFileChanged(bool isFromEarlierContent)
        {
            IReadOnlyList<string> warnings = new HotReloadStaleAddedMemberCallers().Describe(
                new[] { CreateCall(CallerLabel, RetiredLabel) },
                new[] { new HotReloadAddedMemberInfo(RetiredLabel, "Assets/HostPart.cs", null) },
                new[] { CallerPath, HostPath },
                callee => isFromEarlierContent && callee.DeclaringFilePath == HostPath);

            string expected = string.Format(
                HotReloadStaleAddedMemberCallers.IntoChangedFilesFormat,
                CallerLabel + " calls " + RetiredLabel);
            Assert.That(warnings, Is.EqualTo(isFromEarlierContent ? new[] { expected } : Array.Empty<string>()));
        }

        /// <summary>
        /// What: calls into retired members and calls into members of changed files are told apart, one
        /// warning for each kind.
        /// </summary>
        [Test]
        public void Describe_CallsOfBothKinds_WarnsOncePerKind()
        {
            const string changedLabel = "Ns.Host.Foo()";
            IReadOnlyList<string> warnings = new HotReloadStaleAddedMemberCallers().Describe(
                new[] { CreateCall(CallerLabel, changedLabel), CreateCall(CallerLabel, RetiredLabel) },
                new[] { new HotReloadAddedMemberInfo(changedLabel, HostPath, null) },
                new[] { CallerPath },
                callee => true);

            Assert.That(
                warnings,
                Is.EqualTo(new[]
                {
                    string.Format(
                        HotReloadStaleAddedMemberCallers.IntoRetiredMembersFormat,
                        CallerLabel + " calls " + RetiredLabel),
                    string.Format(
                        HotReloadStaleAddedMemberCallers.IntoChangedFilesFormat,
                        CallerLabel + " calls " + changedLabel)
                }));
        }

        /// <summary>
        /// What: a run that touched only the caller's file, or only the file that declared the
        /// member, still reports the call; a run that touched neither does not.
        /// </summary>
        [TestCase(CallerPath, true)]
        [TestCase(HostPath, true)]
        [TestCase("Assets/Other.cs", false)]
        public void Describe_ReportsOnlyWhenTheRunTouchedEitherEnd(string pathInRun, bool expectWarning)
        {
            IReadOnlyList<string> warnings = new HotReloadStaleAddedMemberCallers().Describe(
                new[] { CreateCall(CallerLabel, RetiredLabel) },
                Array.Empty<HotReloadAddedMemberInfo>(),
                new[] { pathInRun },
                callee => true);

            Assert.That(warnings, Has.Count.EqualTo(expectWarning ? 1 : 0));
        }

        /// <summary>
        /// What: several stale calls are listed once each, in ordinal order, whatever order the
        /// generations reported them in.
        /// </summary>
        [Test]
        public void Describe_ListsEachStaleCallOnceInOrdinalOrder()
        {
            IReadOnlyList<string> warnings = new HotReloadStaleAddedMemberCallers().Describe(
                new[]
                {
                    CreateCall("Ns.Caller.Zed()", RetiredLabel),
                    CreateCall(CallerLabel, RetiredLabel),
                    CreateCall(CallerLabel, RetiredLabel)
                },
                Array.Empty<HotReloadAddedMemberInfo>(),
                new[] { CallerPath },
                callee => true);

            Assert.That(
                warnings,
                Is.EqualTo(new[]
                {
                    string.Format(
                        HotReloadStaleAddedMemberCallers.IntoRetiredMembersFormat,
                        CallerLabel + " calls " + RetiredLabel + ", Ns.Caller.Zed() calls " + RetiredLabel)
                }));
        }

        private static HotReloadAddedMemberCall CreateCall(string callerLabel, string calleeLabel)
        {
            return new HotReloadAddedMemberCall(
                callerLabel,
                CallerPath,
                new HotReloadCalledAddedMember(calleeLabel, HostPath, "hash"));
        }
    }
}
