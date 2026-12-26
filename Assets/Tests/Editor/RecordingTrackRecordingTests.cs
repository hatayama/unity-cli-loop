using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies --track inside a recording: the composed frames the encoder gets, the values in the sidecar and
    /// response, persistence across an auto-stop, and the checks that refuse --track before anything starts.
    /// </summary>
    public sealed class RecordingTrackRecordingTests
    {
        private const int Width = 160;
        private const int Height = 4;
        private readonly List<GameObject> _created = new List<GameObject>();
        private string _directory;
        private string _root;
        private RecordingTrackFixture _fixture;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "uloop-track-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _root = "TrackRec" + Guid.NewGuid().ToString("N").Substring(0, 8);
            GameObject root = new GameObject(_root);
            _created.Add(root);
            GameObject player = new GameObject("Player");
            player.transform.SetParent(root.transform, false);
            _fixture = player.AddComponent<RecordingTrackFixture>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject gameObject in _created)
            {
                if (gameObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(gameObject);
                }
            }

            _created.Clear();
            LastCompletedRecordingStore.Clear();
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        private RecordingTrackPipeline CreatePipeline(params string[] members)
        {
            RecordingTrackTypeCatalog catalog = new RecordingTrackTypeCatalog(
                new List<Type> { typeof(RecordingTrackFixture) },
                AppDomain.CurrentDomain.GetAssemblies());
            List<RecordingTrackBinding> bindings = new List<RecordingTrackBinding>();
            foreach (string member in members)
            {
                RecordingTrackSpec spec = RecordingTrackSpecParser.Parse($"/{_root}/Player:RecordingTrackFixture.{member}").Spec;
                bindings.Add(RecordingTrackMemberResolver.Resolve(spec, catalog).Binding);
            }

            RecordingTrackPipeline pipeline = new RecordingTrackPlan(bindings).CreatePipeline(Width, Height, 16384, out string error);
            Assert.That(error, Is.Null);
            return pipeline;
        }

        /// <summary>
        /// What: the composed texture is the game frame on top of the band, with the game pixels unchanged.
        /// </summary>
        [Test]
        public void Compose_PutsGamePixelsAboveTheBandUnchanged()
        {
            RecordingTrackPipeline pipeline = CreatePipeline("Speed");
            Texture2D frame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            try
            {
                Color32 game = new Color32(10, 200, 30, 255);
                Color32[] pixels = new Color32[Width * Height];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = game;
                }

                frame.SetPixels32(pixels);
                RecordingTrackSlot[] slots = pipeline.Sample(0.0);

                Texture2D composed = pipeline.Compose(frame, slots, 0, 0.0);

                Assert.That(composed.width, Is.EqualTo(Width));
                Assert.That(composed.height, Is.EqualTo(Height + pipeline.BandHeight));
                Color32[] raw = composed.GetPixels32();
                int bandPixels = Width * pipeline.BandHeight;
                for (int i = bandPixels; i < raw.Length; i++)
                {
                    Assert.That(raw[i], Is.EqualTo(game));
                }

                Assert.That(raw[0], Is.EqualTo(TrackBandRenderer.BackgroundColor));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(frame);
                pipeline.Dispose();
            }
        }

        /// <summary>
        /// What: a recording with tracks encodes taller frames, analyzes game-size frames, and writes values and summaries.
        /// </summary>
        [Test]
        public void Session_WithTracks_EncodesBandAndWritesValues()
        {
            RecordingTrackPipeline pipeline = CreatePipeline("Speed", "Title");
            RecordingEncoder encoder = new RecordingEncoder(Width, Height + pipeline.BandHeight);
            double now = 0.0;
            VideoRecordingSession session = new VideoRecordingSession(
                encoder,
                new SolidFrameSource(),
                () => now,
                30,
                60.0,
                Path.Combine(_directory, "clip.mp4"),
                RecordVideoQuality.medium,
                new RecordingFrameAnalyzer(Width, Height),
                null,
                pipeline);

            _fixture.Speed = 1f;
            now = 0.1;
            session.Tick();
            _fixture.Speed = 2f;
            now = 0.2;
            session.Tick();
            session.Stop(RecordVideoConstants.StoppedByCli);
            VideoRecordingSnapshot snapshot = session.Snapshot();

            Assert.That(encoder.Sizes, Is.All.EqualTo((Width, Height + pipeline.BandHeight)));
            Assert.That(snapshot.Height, Is.EqualTo(Height + pipeline.BandHeight));
            Assert.That(snapshot.TrackBandHeight, Is.EqualTo(pipeline.BandHeight));
            RecordingAnalysisDocument document = snapshot.Analysis.Document;
            Assert.That(document.Width, Is.EqualTo(Width));
            Assert.That(document.Height, Is.EqualTo(Height));
            Assert.That(document.Samples[0].Values, Is.EqualTo(new object[] { 1f, "ready" }));
            Assert.That(document.Samples[1].Values, Is.EqualTo(new object[] { 2f, "ready" }));
            Assert.That(document.Timeline.Frames[0].Values, Is.EqualTo(new object[] { 1f, "ready" }));
            Assert.That(document.Tracks[0].Max, Is.EqualTo(2f));
            Assert.That(document.Tracks[1].ValueType, Is.EqualTo("string"));
            RecordingAnalysisDocument reread = RecordingAnalysisDocument.TryRead(snapshot.Analysis.Path);
            Assert.That(reread.Tracks[0].Label, Is.EqualTo("Player.Speed"));
            Assert.That(reread.Samples[1].Values, Is.EqualTo(new object[] { 2.0, "ready" }));
        }

        /// <summary>
        /// What: a capture whose frame the encoder refuses still records the track values for that capture.
        /// </summary>
        [Test]
        public void Session_EncoderRefusesFrame_ValuesAreStillRecorded()
        {
            RecordingTrackPipeline pipeline = CreatePipeline("Speed");
            RecordingEncoder encoder = new RecordingEncoder(Width, Height + pipeline.BandHeight) { Accepts = false };
            double now = 0.0;
            VideoRecordingSession session = new VideoRecordingSession(
                encoder,
                new SolidFrameSource(),
                () => now,
                30,
                60.0,
                Path.Combine(_directory, "clip.mp4"),
                RecordVideoQuality.medium,
                new RecordingFrameAnalyzer(Width, Height),
                null,
                pipeline);

            now = 0.1;
            session.Tick();
            session.Stop(RecordVideoConstants.StoppedByCli);

            VideoRecordingSnapshot snapshot = session.Snapshot();
            Assert.That(snapshot.EncodedFrameCount, Is.EqualTo(0));
            Assert.That(snapshot.Analysis.Document.Tracks[0].ValueFrames, Is.EqualTo(1));
        }

        /// <summary>
        /// What: when the band cannot be drawn, the due frames are counted as skipped instead of encoded,
        /// and the recording keeps running so later ticks are still handled.
        /// </summary>
        [Test]
        public void Session_BandCompositionFails_SkipsFramesAndKeepsRecording()
        {
            RecordingTrackPipeline pipeline = CreatePipeline("Speed");
            // Two extra rows make the session's capture height disagree with the pipeline's, so Compose throws.
            RecordingEncoder encoder = new RecordingEncoder(Width, Height + pipeline.BandHeight + 2);
            double now = 0.0;
            VideoRecordingSession session = new VideoRecordingSession(
                encoder,
                new SolidFrameSource(),
                () => now,
                30,
                60.0,
                Path.Combine(_directory, "clip.mp4"),
                RecordVideoQuality.medium,
                new RecordingFrameAnalyzer(Width, Height + 2),
                null,
                pipeline);

            now = 0.1;
            session.Tick();
            int skippedAfterFirstTick = session.Snapshot().SkippedFrameCount;
            now = 0.2;
            session.Tick();
            VideoRecordingSnapshot running = session.Snapshot();
            session.Stop(RecordVideoConstants.StoppedByCli);

            Assert.That(encoder.Sizes, Is.Empty);
            Assert.That(running.EncodedFrameCount, Is.EqualTo(0));
            Assert.That(skippedAfterFirstTick, Is.GreaterThan(0));
            Assert.That(running.SkippedFrameCount, Is.GreaterThan(skippedAfterFirstTick));
        }

        /// <summary>
        /// What: a recording stopped while its frame is being read does not sample or analyze that frame,
        /// because Stop already released the frame texture and summarized the tracks.
        /// </summary>
        [Test]
        public void Session_StoppedDuringFrameRead_DoesNotTouchTheReleasedFrame()
        {
            RecordingTrackPipeline pipeline = CreatePipeline("Speed");
            RecordingEncoder encoder = new RecordingEncoder(Width, Height + pipeline.BandHeight);
            StoppingFrameSource source = new StoppingFrameSource();
            double now = 0.0;
            VideoRecordingSession session = new VideoRecordingSession(
                encoder,
                source,
                () => now,
                30,
                60.0,
                Path.Combine(_directory, "clip.mp4"),
                RecordVideoQuality.medium,
                new RecordingFrameAnalyzer(Width, Height),
                null,
                pipeline);
            source.OnRead = () => session.Stop(RecordVideoConstants.StoppedByCli);

            now = 0.1;
            Assert.DoesNotThrow(() => session.Tick());

            VideoRecordingSnapshot snapshot = session.Snapshot();
            Assert.That(encoder.Sizes, Is.Empty);
            Assert.That(snapshot.Analysis.Document.Tracks[0].ValueFrames, Is.EqualTo(0));
        }

        /// <summary>
        /// What: an auto-stopped recording read back from the store keeps its band height and its tracks, even without a burst sheet.
        /// </summary>
        [Test]
        public void Store_RoundTrip_KeepsBandHeightAndTracks()
        {
            RecordingAnalysisDocument document = new RecordingAnalysisDocument
            {
                Tracks = new List<RecordingTrackSummary> { new RecordingTrackSummary { Spec = "P:C.x", Label = "P.x" } }
            };
            string analysisPath = Path.Combine(_directory, "clip_frames.json");
            File.WriteAllText(analysisPath, JsonConvert.SerializeObject(document));
            VideoRecordingSnapshot snapshot = new VideoRecordingSnapshot(
                Path.Combine(_directory, "clip.mp4"), Width, Height + 58, 30, 3, 0, 0.1,
                RecordVideoConstants.StoppedByMaxDuration, false, "medium",
                new RecordingAnalysisResult(analysisPath, document), null, null, 58);

            LastCompletedRecordingStore.Save(snapshot);
            VideoRecordingSnapshot restored = LastCompletedRecordingStore.TryRead().Snapshot;
            RecordVideoResponse response = new RecordVideoResponse();
            RecordVideoResponseAnalysisMapper.Apply(response, restored);

            Assert.That(restored.TrackBandHeight, Is.EqualTo(58));
            Assert.That(response.TrackBandHeight, Is.EqualTo(58));
            Assert.That(response.Tracks[0].Label, Is.EqualTo("P.x"));
            Assert.That(response.BurstFrames, Is.Null);
        }

        /// <summary>
        /// What: --track with stop or mark is refused before the action runs, while an empty --track changes nothing.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_TrackWithNonStartAction_IsRefusedBeforeDispatch()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();

            RecordVideoResponse stop = await useCase.ExecuteAsync(
                new RecordVideoSchema { Action = RecordVideoAction.stop, Track = new[] { "P:C.x" } },
                CancellationToken.None);
            RecordVideoResponse mark = await useCase.ExecuteAsync(
                new RecordVideoSchema { Action = RecordVideoAction.mark, Track = new[] { "P:C.x" } },
                CancellationToken.None);
            RecordVideoResponse emptyStatus = await useCase.ExecuteAsync(
                new RecordVideoSchema { Action = RecordVideoAction.status, Track = new string[0] },
                CancellationToken.None);

            Assert.That(stop.Success, Is.False);
            Assert.That(stop.Message, Does.Contain("--track"));
            Assert.That(mark.Success, Is.False);
            Assert.That(mark.Message, Does.Contain("--track"));
            Assert.That(emptyStatus.Success, Is.True);
        }

        /// <summary>
        /// What: a start with a spec that cannot be read fails with the spec named and writes no file.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartWithBadSpec_FailsWithoutFile()
        {
            // .webm because Linux refuses .mp4 before the spec is read.
            string outputPath = Path.Combine(_directory, "bad.webm");
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                WindowName = "NoSuchWindow-uloop-test",
                OutputPath = outputPath,
                Track = new[] { $"{_root}/Player:RecordingTrackFixture.UserProperty" }
            };

            RecordVideoResponse response = await new RecordVideoUseCase().ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("UserProperty"));
            Assert.That(File.Exists(outputPath), Is.False);
            Assert.That(RecordVideoService.IsRecording, Is.False);
        }

        /// <summary>
        /// What: the real camelCase parameter conversion accepts string specs and refuses numbers, booleans and nulls.
        /// </summary>
        [Test]
        public void Schema_TrackConversion_AcceptsOnlyStrings()
        {
            JsonSerializer serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver()
            });

            RecordVideoSchema strings = JObject.Parse("{\"track\":[\"P:C.x\",\"Q:D.y\"]}").ToObject<RecordVideoSchema>(serializer);

            Assert.That(strings.Track, Is.EqualTo(new[] { "P:C.x", "Q:D.y" }));
            Assert.Throws<JsonSerializationException>(
                () => JObject.Parse("{\"track\":[\"P:C.x\",1]}").ToObject<RecordVideoSchema>(serializer));
            Assert.Throws<JsonSerializationException>(
                () => JObject.Parse("{\"track\":[true]}").ToObject<RecordVideoSchema>(serializer));
            Assert.Throws<JsonSerializationException>(
                () => JObject.Parse("{\"track\":[null]}").ToObject<RecordVideoSchema>(serializer));
        }

        /// <summary>
        /// Encoder double that remembers the size of every texture it was given.
        /// </summary>
        private sealed class RecordingEncoder : IVideoFrameEncoder
        {
            internal RecordingEncoder(int width, int height)
            {
                Width = width;
                Height = height;
            }

            internal List<(int, int)> Sizes { get; } = new List<(int, int)>();

            internal bool Accepts { get; set; } = true;

            public int Width { get; }

            public int Height { get; }

            public bool AddFrame(Texture2D texture)
            {
                Sizes.Add((texture.width, texture.height));
                return Accepts;
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// Frame source double that always delivers a frame without touching its pixels.
        /// </summary>
        private sealed class SolidFrameSource : IGameViewFrameSource
        {
            public bool IsSourceClosed => false;

            public bool TryReadFrame(Texture2D destination)
            {
                return true;
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// Frame source double that runs a callback while reading, the way a window repaint can reach Editor code.
        /// </summary>
        private sealed class StoppingFrameSource : IGameViewFrameSource
        {
            internal Action OnRead { get; set; }

            public bool IsSourceClosed => false;

            public bool TryReadFrame(Texture2D destination)
            {
                OnRead?.Invoke();
                return true;
            }

            public void Dispose()
            {
            }
        }
    }
}
