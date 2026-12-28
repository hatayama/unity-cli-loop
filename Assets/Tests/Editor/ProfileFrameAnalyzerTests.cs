using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how recorded frames become causes, averages and garbage, with hand-written frames.
    /// </summary>
    public class ProfileFrameAnalyzerTests
    {
        private const double SlowFrameMs = 16.7;
        private const string Spiker = "Assembly-CSharp.dll!::Spiker.Update() [Invoke]";
        private const string Spawner = "Assembly-CSharp.dll!Game::Spawner.Update() [Invoke]";

        /// <summary>
        /// Verifies a frame's time is the PlayerLoop's, not the Editor's around it, and that several of them in one frame add up.
        /// </summary>
        [Test]
        public void Complete_CountsOnlyThePlayerLoop()
        {
            ProfileNumbers numbers = Analyze(
                Item("Main Thread", 100,
                    Item("PlayerLoop", 5, Scripts(4, Item(Spiker, 4))),
                    Item("EditorLoop", 90),
                    Item("PlayerLoop", 2)));

            Assert.That(numbers.Frames, Is.EqualTo(1));
            Assert.That(numbers.WorstMs, Is.EqualTo(7).Within(1e-9));
            Assert.That(numbers.SlowFrameCount, Is.Zero);
        }

        /// <summary>
        /// Verifies a frame in which the game did not advance is not counted: a repaint also has a PlayerLoop.
        /// </summary>
        [Test]
        public void Complete_LeavesOutFramesWithoutAGameUpdate()
        {
            ProfileNumbers numbers = Analyze(Item("Main Thread", 30, Item("PlayerLoop", 20)));

            Assert.That(numbers.Frames, Is.Zero);
        }

        /// <summary>
        /// Verifies the median, the 95th percentile and the worst frame of a known set.
        /// </summary>
        [Test]
        public void Complete_ReportsMedianP95AndWorst()
        {
            ProfileNumbers numbers = Analyze(
                Enumerable.Range(1, 100).Select(ms => Frame(Item(Spiker, ms), ms)).ToArray());

            Assert.That(numbers.MedianMs, Is.EqualTo(51).Within(1e-9));
            Assert.That(numbers.P95Ms, Is.EqualTo(96).Within(1e-9));
            Assert.That(numbers.WorstMs, Is.EqualTo(100).Within(1e-9));
        }

        /// <summary>
        /// Verifies the wait for a frame rate limit or the display is neither frame time, nor a cause, nor time of an item.
        /// </summary>
        [TestCase("WaitForTargetFPS")]
        [TestCase("Gfx.WaitForPresentOnGfxThread")]
        [TestCase("WaitForLastPresentation")]
        public void Complete_LeavesOutWaiting(string wait)
        {
            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 33,
                    Item("TimeUpdate.WaitForLastPresentationAndUpdateTime", 10),
                    Item("PostLateUpdate.FinishFrameRendering", 21, Item(wait, 20, Item("Semaphore.WaitForSignal", 20))),
                    Scripts(2, Item(Spiker, 2))));

            Assert.That(numbers.WorstMs, Is.EqualTo(3).Within(1e-9));
            Assert.That(numbers.SlowFrameCount, Is.Zero);
            Assert.That(numbers.Times.Select(time => time.Name), Has.None.EqualTo(wait).And.None.Contains("Semaphore"));
            Assert.That(numbers.Times.Sum(time => time.Milliseconds), Is.EqualTo(3).Within(1e-9));
        }

        /// <summary>
        /// Verifies uloop's own overlays, which show simulated input in the game, are neither frame time, nor a cause, nor
        /// garbage, while a script that a hot reload runs through uloop still counts.
        /// </summary>
        [Test]
        public void Complete_LeavesOutTheOverlaysOfUloop()
        {
            const string overlay =
                "UnityCLILoop.Runtime.dll!Uloop::SimulateKeyboardOverlay.LateUpdate() [Invoke]";
            const string reloaded =
                "UnityCLILoop.FirstPartyTools.HotReload.Editor.dll!Uloop::HotReloadUpdateProxy.Update() [Invoke]";

            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 112,
                    Item("LateBehaviourUpdate", 108,
                        Item(overlay, 107, Item("Font.CacheFontForText", 100, Allocation(500)))),
                    Scripts(4, Item(Spiker, 1, Allocation(20)), Item(reloaded, 2))));

            Assert.That(numbers.WorstMs, Is.EqualTo(5).Within(1e-9));
            Assert.That(numbers.SlowFrameCount, Is.Zero);
            Assert.That(numbers.Times.Select(time => time.Name), Has.None.Contains("Overlay").And.None.Contains("Font"));
            Assert.That(numbers.Times.Select(time => time.Name), Has.Some.Contains("HotReloadUpdateProxy"));
            Assert.That(numbers.GarbageBytes, Is.EqualTo(20).Within(1e-9));
        }

        /// <summary>
        /// Verifies the cause is the hot path without the engine's wrappers, that it stops at the engine call a script made
        /// instead of the parts of that call, and that it goes on when the call runs another script.
        /// </summary>
        [Test]
        public void SlowFrames_NameTheHotPathWithoutWrappers()
        {
            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 20,
                    Item("UpdateScene", 20,
                        Scripts(19, Item(Spawner, 18, Item("Instantiate", 17, Item("Instantiate.Produce", 16)))))),
                Frame(Item(Spawner, 30, Item("Instantiate", 30, Item("Awake", 30, Item(Spiker, 30)))), 30));

            Assert.That(
                numbers.SlowFrames.Select(cause => (cause.Cause, cause.LinesTarget)),
                Is.EqualTo(new[]
                {
                    ("Game.Spawner.Update() > Instantiate > Spiker.Update()", "Spiker.Update"),
                    ("Game.Spawner.Update() > Instantiate", "Game.Spawner.Update")
                }));
        }

        /// <summary>
        /// Verifies many instances of one script that take little each are found as one cause.
        /// </summary>
        [Test]
        public void SlowFrames_CountItemsOfTheSameNameTogether()
        {
            Node[] spawners = Enumerable.Range(0, 10).Select(_ => Item(Spawner, 1.5)).ToArray();
            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 20, Scripts(20, spawners.Append(Item(Spiker, 5)).ToArray())));

            Assert.That(numbers.SlowFrames.Single().Cause, Is.EqualTo("Game.Spawner.Update()"));
        }

        /// <summary>
        /// Verifies a frame that no single script made slow names the largest one and says that there are several, instead of
        /// the engine's name for the stage they run in.
        /// </summary>
        [Test]
        public void SlowFrames_WithoutAHotScript_NameTheLargestOfSeveral()
        {
            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 20,
                    Scripts(20,
                        Item(Spawner, 7),
                        Item(Spiker, 6),
                        Item("Assembly-CSharp.dll!::Third.Update() [Invoke]", 5))));

            Assert.That(numbers.SlowFrames.Single().Cause, Is.EqualTo("Several, most time in Game.Spawner.Update()"));
        }

        /// <summary>
        /// Verifies a stage of the frame that worked itself keeps its name, because nothing below it says more.
        /// </summary>
        [Test]
        public void SlowFrames_WhenAStageWorksItself_NameTheStage()
        {
            ProfileNumbers numbers = Analyze(
                Item("PlayerLoop", 20,
                    Item("FixedUpdate.PhysicsFixedUpdate", 18, Item("Physics.Processing", 1)),
                    Scripts(1, Item(Spiker, 1))));

            Assert.That(numbers.SlowFrames.Single().Cause, Is.EqualTo("FixedUpdate.PhysicsFixedUpdate"));
            Assert.That(numbers.SlowFrames.Single().LinesTarget, Is.Null);
        }

        /// <summary>
        /// Verifies causes are grouped with their count, median and worst frame, and the one with the most time comes first.
        /// </summary>
        [Test]
        public void SlowFrames_AreGroupedByCauseWithTheMostTimeFirst()
        {
            ProfileNumbers numbers = Analyze(
                Frame(Item(Spawner, 20), 20),
                Frame(Item(Spawner, 21), 21),
                Frame(Item(Spiker, 180), 180),
                Frame(Item(Spawner, 19), 19),
                Frame(Item(Spiker, 5), 5));

            Assert.That(numbers.SlowFrameCount, Is.EqualTo(4));
            Assert.That(
                numbers.SlowFrames.Select(cause => (cause.Cause, cause.Frames, cause.MedianMs, cause.WorstMs)),
                Is.EqualTo(new[] { ("Spiker.Update()", 1, 180.0, 180.0), ("Game.Spawner.Update()", 3, 20.0, 21.0) }));
        }

        /// <summary>
        /// Verifies the time of an item is its own, averaged over all frames, and that an allocation's time belongs to the
        /// method that made it.
        /// </summary>
        [Test]
        public void Times_AreSelfTimePerFrame()
        {
            ProfileNumbers numbers = Analyze(
                Frame(Item(Spawner, 10, Item("Instantiate", 6), Item("GC.Alloc", 1)), 10),
                Frame(Item(Spiker, 0), 0));

            Dictionary<string, double> times = numbers.Times.ToDictionary(time => time.Name, time => time.Milliseconds);
            Assert.That(times["Game.Spawner.Update()"], Is.EqualTo(2).Within(1e-9));
            Assert.That(times["Instantiate"], Is.EqualTo(3).Within(1e-9));
            Assert.That(times.Keys, Has.None.EqualTo("GC.Alloc"));
        }

        /// <summary>
        /// Verifies garbage is counted to the method that allocated, also when the engine did it on its behalf, and averaged
        /// over all frames, each method's and all of it.
        /// </summary>
        [Test]
        public void Garbage_BelongsToTheAllocatingMethod()
        {
            ProfileNumbers numbers = Analyze(
                Frame(Item(Spawner, 1, Allocation(100), Item("Instantiate", 1, Allocation(300))), 1),
                Frame(Item(Spiker, 1, Allocation(1000)), 1));

            Assert.That(
                numbers.Garbage.Select(garbage => (garbage.Name, garbage.Bytes)),
                Is.EqualTo(new[] { ("Spiker.Update()", 500.0), ("Game.Spawner.Update()", 200.0) }));
            Assert.That(numbers.GarbageBytes, Is.EqualTo(700).Within(1e-9));
        }

        private static ProfileNumbers Analyze(params Node[] frames)
        {
            ProfileFrameAnalyzer analyzer = new ProfileFrameAnalyzer(SlowFrameMs);
            foreach (Node frame in frames)
            {
                List<ProfileSample> samples = new List<ProfileSample>();
                frame.AddTo(samples);
                analyzer.Add(samples);
            }

            return analyzer.Complete();
        }

        private static Node Frame(Node script, double milliseconds)
        {
            return Item("PlayerLoop", milliseconds, Scripts(milliseconds, script));
        }

        private static Node Scripts(double milliseconds, params Node[] scripts)
        {
            return Item("Update.ScriptRunBehaviourUpdate", milliseconds, Item("BehaviourUpdate", milliseconds, scripts));
        }

        private static Node Allocation(long bytes)
        {
            return new Node("GC.Alloc", 0, bytes, new Node[0]);
        }

        private static Node Item(string name, double milliseconds, params Node[] children)
        {
            return new Node(name, milliseconds, 0, children);
        }

        private sealed class Node
        {
            private readonly string _name;
            private readonly double _milliseconds;
            private readonly long _bytes;
            private readonly Node[] _children;

            internal Node(string name, double milliseconds, long bytes, Node[] children)
            {
                _name = name;
                _milliseconds = milliseconds;
                _bytes = bytes;
                _children = children;
            }

            internal void AddTo(List<ProfileSample> samples)
            {
                ProfileMarker marker = ProfileMarker.Read(_name, new ScriptsOfTheProject());
                samples.Add(new ProfileSample(marker, _milliseconds, _children.Length, _bytes, 0));
                foreach (Node child in _children)
                {
                    child.AddTo(samples);
                }
            }
        }

        private sealed class ScriptsOfTheProject : IProfiledCode
        {
            public bool IsProjectAssembly(string assemblyName) => assemblyName == "Assembly-CSharp";

            public string FindTypeName(string assemblyName, string namespaceName, string typeName, string methodName) => null;
        }
    }
}
