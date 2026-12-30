using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// What the hot-reload command has to do with reload on save: it switches it, reports it, and
    /// tells it what a requested reload did.
    /// </summary>
    public sealed class HotReloadOnSaveSwitchTests
    {
        private const string Player = "Assets/Game/Player.cs";
        private const string Enemy = "Assets/Game/Enemy.cs";

        private HotReloadOnSaveTestScope _onSave;

        [SetUp]
        public void SetUp()
        {
            _onSave = new HotReloadOnSaveTestScope();
        }

        [TearDown]
        public void TearDown()
        {
            _onSave.Dispose();
        }

        /// <summary>
        /// Verifies that switching it on in Play Mode makes it work at once, and that Unity leaves
        /// changed scripts alone from then on.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_OnSaveOn_InPlayMode_WorksAtOnce()
        {
            _onSave.Host.IsOn = false;

            JObject response = await ExecuteAsync(new JObject { ["OnSave"] = "on" });

            Assert.That(_onSave.Host.IsOn, Is.True);
            Assert.That(_onSave.IsAutoRefreshHeld, Is.True);
            Assert.That(response.Value<bool>("Success"), Is.True);
            Assert.That(response.Value<bool>("AutoRefreshHeld"), Is.True);
            Assert.That(response["OnSave"].Value<bool>("Enabled"), Is.True);
            Assert.That(response["OnSave"].Value<bool>("Active"), Is.True);
            Assert.That(response.Value<string>("Message"), Does.Contain("go live by themselves"));
        }

        /// <summary>
        /// Verifies that switching it on outside Play Mode says that it waits for the next one, and
        /// lets Unity compile as usual until then.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_OnSaveOn_OutsidePlayMode_SaysWhenItWorks()
        {
            _onSave.Host.IsOn = false;
            _onSave.Host.IsPlaying = false;

            JObject response = await ExecuteAsync(new JObject { ["OnSave"] = "on" });

            Assert.That(_onSave.Host.IsOn, Is.True);
            Assert.That(_onSave.IsAutoRefreshHeld, Is.False);
            Assert.That(response["OnSave"].Value<bool>("Enabled"), Is.True);
            Assert.That(response["OnSave"].Value<bool>("Active"), Is.False);
            Assert.That(response.Value<string>("Message"), Does.Contain("in Play Mode only"));
        }

        /// <summary>
        /// Verifies that switching it off ends it and gives Auto Refresh back, with the word on edits
        /// that Unity compiles later.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_OnSaveOff_EndsIt()
        {
            HotReloadAutoRefreshHold.SyncToActiveChanges();

            JObject response = await ExecuteAsync(new JObject { ["OnSave"] = "off" });

            Assert.That(_onSave.Host.IsOn, Is.False);
            Assert.That(_onSave.IsAutoRefreshHeld, Is.False);
            Assert.That(response["OnSave"].Value<bool>("Enabled"), Is.False);
            Assert.That(response["OnSave"].Value<bool>("Active"), Is.False);
            Assert.That(response.Value<string>("Message"), Does.Contain("is off"));
            Assert.That(
                response["Warnings"].Values<string>(),
                Is.EqualTo(new[] { HotReloadAutoRefreshHoldConstants.ReleaseDeferredWarning }));
        }

        /// <summary>
        /// Verifies that the switch is refused beside any other option, before it changes anything:
        /// one response could not say what became of both.
        /// </summary>
        [TestCase("Files", "[\"Assets/Game/Player.cs\"]")]
        [TestCase("RevertAll", "true")]
        [TestCase("Status", "true")]
        [TestCase("CompileOnSkip", "\"off\"")]
        public async Task ExecuteAsync_OnSaveWithAnotherOption_IsRefused(string option, string value)
        {
            _onSave.Host.IsOn = false;

            JObject response = await ExecuteAsync(new JObject
            {
                ["OnSave"] = "on",
                [option] = JToken.Parse(value)
            });

            Assert.That(_onSave.Host.IsOn, Is.False);
            Assert.That(response.Value<bool>("Success"), Is.False);
            Assert.That(response.Value<string>("ErrorCode"), Is.EqualTo("HOT_RELOAD_ON_SAVE_CONFLICT"));
            Assert.That(response["NextActions"].Values<string>().First(), Does.Contain("--on-save on"));
        }

        /// <summary>
        /// Verifies that --status says what became of the last reload that ran by itself and which
        /// saved scripts are not live, and leaves out what there is nothing to say about.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Status_DescribesReloadOnSave()
        {
            JToken beforeTheFirst = (await ExecuteAsync(new JObject { ["Status"] = true }))["OnSave"];
            _onSave.Host.Refuse("broken", "CS1002: ; expected");
            _onSave.Host.Save(Player, "broken");
            UpdateUntilSettled();

            JToken afterwards = (await ExecuteAsync(new JObject { ["Status"] = true }))["OnSave"];

            Assert.That(
                ((JObject)beforeTheFirst).Properties().Select(property => property.Name),
                Is.EqualTo(new[] { "Enabled", "Active" }));
            Assert.That(afterwards["LastReload"]["Applied"].Values<string>(), Is.Empty);
            Assert.That(afterwards["LastReload"]["NotLive"].Values<string>(), Is.EqualTo(new[] { Player }));
            Assert.That(afterwards["NotLive"].Single().Value<string>("File"), Is.EqualTo(Player));
            Assert.That(afterwards["NotLive"].Single().Value<string>("Reason"), Is.EqualTo("CS1002: ; expected"));
        }

        /// <summary>
        /// Verifies that the block says everything it holds, and that empty parts of it are left out.
        /// </summary>
        [Test]
        public void Status_InTheResponseJson_LeavesOutWhatIsEmpty()
        {
            string[] none = Array.Empty<string>();
            HotReloadOnSaveState silent = new HotReloadOnSaveState(
                isOn: true,
                isActive: true,
                new HotReloadOnSaveLastReload(1.26, new[] { Player }, none, none),
                Array.Empty<SavedEditNotLive>(),
                string.Empty);
            HotReloadOnSaveState telling = new HotReloadOnSaveState(
                isOn: true,
                isActive: true,
                new HotReloadOnSaveLastReload(1, none, new[] { Enemy }, new[] { "A warning." }),
                Array.Empty<SavedEditNotLive>(),
                "Unity is compiling.");

            Assert.That(
                ToJson(HotReloadOnSaveStatus.From(silent)).ToString(Formatting.None),
                Is.EqualTo("{\"Enabled\":true,\"Active\":true,\"LastReload\":{\"SecondsAgo\":1.3,\"Applied\":[\"" + Player + "\"]}}"));
            Assert.That(
                ToJson(HotReloadOnSaveStatus.From(telling)).ToString(Formatting.None),
                Is.EqualTo(
                    "{\"Enabled\":true,\"Active\":true,\"LastReload\":{\"SecondsAgo\":1.0,\"Applied\":[],\"NotLive\":[\"" + Enemy
                    + "\"],\"Warnings\":[\"A warning.\"]},\"Message\":\"Unity is compiling.\"}"));
        }

        /// <summary>
        /// Verifies that a requested reload is not repeated by itself for the same content, and that
        /// its own response says nothing about reload on save.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Files_IsNotRepeatedByItself()
        {
            _onSave.Host.IsInUse = true;
            _onSave.Host.Save(Player, "v1");
            HotReloadStubOrchestrator orchestrator = new HotReloadStubOrchestrator((files, ct) =>
                Task.FromResult(ResultOf(new HotReloadRunFile(Player, "v1", isChanged: true))));

            JObject response;
            using (HotReloadServicesTestScope.BeginWithOrchestrator(orchestrator))
            {
                response = await ExecuteAsync(new JObject { ["Files"] = new JArray(Player) });
            }

            _onSave.Host.IsInUse = false;
            UpdateUntilSettled();

            Assert.That(response.Property("OnSave"), Is.Null);
            Assert.That(_onSave.Host.LookCount, Is.GreaterThan(0));
            Assert.That(_onSave.Host.Reloads, Is.Empty);
        }

        /// <summary>
        /// Verifies that what the response of a requested reload says about an armed pause point is not said
        /// again by the save after it, whose reload finds the pause point as it was.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Files_LeavesNoWarningOfItsResponseToTheNextSave()
        {
            HotReloadOrchestratorResult result = new HotReloadOrchestratorResult(
                Array.Empty<HotReloadMethodOutcome>(),
                Array.Empty<string>(),
                patchedTotal: 0,
                activePatchTotal: 0,
                suppressedPausePointIds: new[] { "pp-suppressed" },
                files: new[] { new HotReloadRunFile(Player, "v1", isChanged: true) });
            JObject response;
            using (HotReloadServicesTestScope.BeginWithOrchestrator(new HotReloadStubOrchestrator((files, ct) => Task.FromResult(result))))
            {
                response = await ExecuteAsync(new JObject { ["Files"] = new JArray(Player) });
            }

            string said = response["Warnings"].Values<string>().Single(warning => warning.Contains("pp-suppressed"));
            _onSave.Host.NextWarnings = new[] { said };
            _onSave.Host.Save(Player, "v2");
            UpdateUntilSettled();

            SavedEditsReport report = HotReloadCompositionRoot.OnSave.TakeReport("screenshot");
            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that a requested reload after a Play Mode already holds Auto Refresh while it
        /// runs, so that its own response can say so.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_FilesAfterPlayMode_HoldsAutoRefreshDuringTheRun()
        {
            HotReloadCompositionRoot.OnSave.HoldsAutoRefresh(hasActiveChanges: true);
            _onSave.Host.IsPlaying = false;
            bool holdsAfterPlayMode = HotReloadCompositionRoot.OnSave.HoldsAutoRefresh(hasActiveChanges: true);
            bool holdsDuringTheRun = false;
            HotReloadStubOrchestrator orchestrator = new HotReloadStubOrchestrator((files, ct) =>
            {
                holdsDuringTheRun = HotReloadCompositionRoot.OnSave.HoldsAutoRefresh(hasActiveChanges: true);
                return Task.FromResult(ResultOf(new HotReloadRunFile(Player, "v1", isChanged: true)));
            });

            using (HotReloadServicesTestScope.BeginWithOrchestrator(orchestrator))
            {
                await ExecuteAsync(new JObject { ["Files"] = new JArray(Player) });
            }

            Assert.That(holdsAfterPlayMode, Is.False);
            Assert.That(holdsDuringTheRun, Is.True);
        }

        /// <summary>
        /// Verifies that what --revert-all takes off does not come back by itself, not even with a
        /// script that was saved right before it.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_RevertAll_IsNotUndoneByItself()
        {
            _onSave.Host.Save(Player, "v1");
            UpdateUntilSettled();
            _onSave.Host.IsInUse = true;
            _onSave.Host.Save(Enemy, "v1");

            Task<JObject> revert = ExecuteAsync(new JObject { ["RevertAll"] = true });
            UpdateUntilSettled();
            JObject response = await revert;
            _onSave.Host.IsInUse = false;
            UpdateUntilSettled();

            Assert.That(response.Value<bool>("Success"), Is.True);
            Assert.That(_onSave.Host.Reloads, Is.EqualTo(new[] { Player, Enemy }));
        }

        // Lets the Editor update long enough for a look, the moment of quiet and a reload.
        private void UpdateUntilSettled()
        {
            for (int index = 0; index < 100; index++)
            {
                _onSave.Host.Pass(0.01);
                HotReloadCompositionRoot.OnSave.Tick();
            }
        }

        private static HotReloadOrchestratorResult ResultOf(params HotReloadRunFile[] files)
        {
            return new HotReloadOrchestratorResult(
                Array.Empty<HotReloadMethodOutcome>(),
                new List<string>(),
                patchedTotal: 0,
                activePatchTotal: 0,
                files: files);
        }

        private static async Task<JObject> ExecuteAsync(JObject parameters)
        {
            return ToJson(await new HotReloadTool().ExecuteAsync(parameters, CancellationToken.None));
        }

        private static JObject ToJson(object value)
        {
            return JObject.Parse(JsonConvert.SerializeObject(
                value,
                Formatting.None,
                UnityCliLoopJsonResponseSerializerSettings.Settings));
        }
    }
}
