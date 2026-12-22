using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a --track spec string is split into path, type and member chain.
    /// </summary>
    public sealed class RecordingTrackSpecParserTests
    {
        /// <summary>
        /// What: a simple spec splits at the colon into path segments, type name and members.
        /// </summary>
        [Test]
        public void Parse_SimpleSpec_SplitsPathTypeAndMembers()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse("Player/Body:Rigidbody2D.velocity.y");

            Assert.That(result.Error, Is.Null);
            RecordingTrackSpec spec = result.Spec;
            Assert.That(spec.Text, Is.EqualTo("Player/Body:Rigidbody2D.velocity.y"));
            Assert.That(spec.PathSegments, Is.EqualTo(new[] { "Player", "Body" }));
            Assert.That(spec.IsPathAnchored, Is.False);
            Assert.That(spec.TypeKind, Is.EqualTo(RecordingTrackTypeKind.SimpleName));
            Assert.That(spec.TypeName, Is.EqualTo("Rigidbody2D"));
            Assert.That(spec.AssemblyName, Is.Null);
            Assert.That(spec.Members, Is.EqualTo(new[] { "velocity", "y" }));
        }

        /// <summary>
        /// What: a leading slash anchors the path and is not kept as a segment.
        /// </summary>
        [Test]
        public void Parse_LeadingSlash_AnchorsPath()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse("/Root/Child:Transform.position.x");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Spec.IsPathAnchored, Is.True);
            Assert.That(result.Spec.PathSegments, Is.EqualTo(new[] { "Root", "Child" }));
        }

        /// <summary>
        /// What: dots inside object names stay part of the path because only the colon ends it.
        /// </summary>
        [Test]
        public void Parse_DotsInObjectName_StayInPath()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse("Enemy.v2:Health._hp");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Spec.PathSegments, Is.EqualTo(new[] { "Enemy.v2" }));
            Assert.That(result.Spec.Members, Is.EqualTo(new[] { "_hp" }));
        }

        /// <summary>
        /// What: the reserved word GameObject is recognized as the GameObject itself, not a component name.
        /// </summary>
        [Test]
        public void Parse_GameObjectType_IsReservedKind()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse("Door:GameObject.activeSelf");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Spec.TypeKind, Is.EqualTo(RecordingTrackTypeKind.GameObject));
        }

        /// <summary>
        /// What: a bracketed reflection name keeps its namespace dots and nesting plus, and reads the assembly after the comma.
        /// </summary>
        [Test]
        public void Parse_BracketedQualifiedName_ReadsTypeAndAssembly()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse(
                "Player:[MyGame.Combat.Health+Inner, Assembly-CSharp]._hp.max");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Spec.TypeKind, Is.EqualTo(RecordingTrackTypeKind.QualifiedName));
            Assert.That(result.Spec.TypeName, Is.EqualTo("MyGame.Combat.Health+Inner"));
            Assert.That(result.Spec.AssemblyName, Is.EqualTo("Assembly-CSharp"));
            Assert.That(result.Spec.Members, Is.EqualTo(new[] { "_hp", "max" }));
        }

        /// <summary>
        /// What: malformed specs are rejected with a reason instead of being guessed at.
        /// </summary>
        [TestCase("", "empty")]
        [TestCase("Player", "':'")]
        [TestCase(":Health._hp", "path")]
        [TestCase("A//B:Health._hp", "path")]
        [TestCase("A/:Health._hp", "path")]
        [TestCase("/:Health._hp", "path")]
        [TestCase("Player:Health", "member")]
        [TestCase("Player:Health.", "member")]
        [TestCase("Player:Health.a..b", "member")]
        [TestCase("Player:.x", "type")]
        [TestCase("Player:[MyGame.Health._hp", "']'")]
        [TestCase("Player:[MyGame.Health]._hp", "assembly")]
        [TestCase("Player:[, Asm]._hp", "type")]
        [TestCase("Player:[MyGame.Health, Asm]_hp", "'.'")]
        [TestCase("Player:Health.a.b.c.d.e.f.g", "6")]
        public void Parse_MalformedSpec_ReturnsError(string text, string expectedFragment)
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse(text);

            Assert.That(result.Spec, Is.Null);
            Assert.That(result.Error, Does.Contain(expectedFragment));
        }

        /// <summary>
        /// What: a bracketed name cut at its comma, which is what the CLI's comma splitting leaves behind,
        /// points the user to the JSON array form instead of only reporting the missing ']'.
        /// </summary>
        [Test]
        public void Parse_BracketedNameCutAtComma_SuggestsJsonArray()
        {
            RecordingTrackSpecParseResult result = RecordingTrackSpecParser.Parse("Ball:[UnityEngine.Rigidbody");

            Assert.That(result.Spec, Is.Null);
            Assert.That(result.Error, Does.Contain("JSON array"));
        }

        /// <summary>
        /// What: no specs at all means no tracks, so an empty array behaves like an omitted option.
        /// </summary>
        [Test]
        public void ParseAll_EmptyArray_ReturnsNoTracks()
        {
            RecordingTrackSpecListResult result = RecordingTrackSpecParser.ParseAll(new string[0]);

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Specs, Is.Empty);
        }

        /// <summary>
        /// What: more than eight specs are rejected because the band and the response stay bounded.
        /// </summary>
        [Test]
        public void ParseAll_NineSpecs_ReturnsError()
        {
            string[] texts = new string[9];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = "Player:Health._hp" + i;
            }

            RecordingTrackSpecListResult result = RecordingTrackSpecParser.ParseAll(texts);

            Assert.That(result.Specs, Is.Null);
            Assert.That(result.Error, Does.Contain("8"));
        }

        /// <summary>
        /// What: a list error names the failing spec so the caller knows which entry to fix.
        /// </summary>
        [Test]
        public void ParseAll_OneBadSpec_NamesIt()
        {
            RecordingTrackSpecListResult result = RecordingTrackSpecParser.ParseAll(
                new[] { "Player:Health._hp", "Broken" });

            Assert.That(result.Specs, Is.Null);
            Assert.That(result.Error, Does.Contain("Broken"));
        }

        /// <summary>
        /// What: a blank entry, as a trailing comma would produce, is rejected rather than dropped silently.
        /// </summary>
        [Test]
        public void ParseAll_BlankEntry_ReturnsError()
        {
            RecordingTrackSpecListResult result = RecordingTrackSpecParser.ParseAll(
                new[] { "Player:Health._hp", " " });

            Assert.That(result.Specs, Is.Null);
            Assert.That(result.Error, Does.Contain("empty"));
        }
    }
}
