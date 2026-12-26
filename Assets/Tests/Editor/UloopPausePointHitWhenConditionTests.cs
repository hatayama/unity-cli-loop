using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.Runtime;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies parsing and captured-variable evaluation for pause-point hit conditions.
    /// </summary>
    [TestFixture]
    public sealed class UloopPausePointHitWhenConditionTests
    {
        /// <summary>
        /// Verifies each supported operator and literal form parses into a reusable condition.
        /// </summary>
        [TestCase("speed == 1")]
        [TestCase("speed != 1")]
        [TestCase("speed > 1")]
        [TestCase("speed >= 1")]
        [TestCase("speed < 1")]
        [TestCase("speed <= 1")]
        [TestCase("value == null")]
        [TestCase("value != null")]
        [TestCase("enabled == true")]
        [TestCase("enabled != false")]
        [TestCase("label == \"alpha\"")]
        [TestCase("label != 'beta'")]
        [TestCase("this.name == 'Player'")]
        [TestCase("target.name != \"Enemy\"")]
        public void Parse_WhenExpressionUsesSupportedOperatorAndLiteral_Succeeds(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.Condition, Is.Not.Null);
            Assert.That(result.Condition.Expression, Is.EqualTo(expression));
            Assert.That(result.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies malformed expressions explain the accepted hit-when grammar.
        /// </summary>
        [TestCase("")]
        [TestCase("speed ~~ 1")]
        [TestCase("player.speed == 1")]
        public void Parse_WhenExpressionDoesNotMatchGrammar_ReturnsGrammarError(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.Condition, Is.Null);
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo("--hit-when must use '<name> <op> <literal>' where name is an identifier or this, or '<name>.name <op> <quoted string>' for the name of a Unity object. op is ==, !=, >, >=, <, or <=."));
        }

        /// <summary>
        /// Verifies unsupported literal text is rejected before the pause point is armed.
        /// </summary>
        [Test]
        public void Parse_WhenLiteralIsNotSupported_ReturnsLiteralError()
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse("speed == fast");

            Assert.That(result.Condition, Is.Null);
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo("--hit-when literal must be null, true, false, an invariant number, or a quoted string."));
        }

        /// <summary>
        /// Verifies an object name is only compared with text, so a condition that could never match is
        /// rejected before the pause point is armed.
        /// </summary>
        [TestCase("this.name == null")]
        [TestCase("this.name == 5")]
        public void Parse_WhenObjectNameIsNotComparedWithText_ReturnsNameLiteralError(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.Condition, Is.Null);
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo("--hit-when must compare '<name>.name' with a quoted string."));
        }

        /// <summary>
        /// Verifies unescaped delimiter characters inside quoted literals are rejected.
        /// </summary>
        [TestCase("label == \"a\" \"b\"")]
        [TestCase("label == 'a' 'b'")]
        public void Parse_WhenQuotedLiteralContainsItsDelimiter_ReturnsLiteralError(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.Condition, Is.Null);
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo("--hit-when literal must be null, true, false, an invariant number, or a quoted string."));
        }

        /// <summary>
        /// Verifies non-numeric literals reject ordering operators at parse time.
        /// </summary>
        [TestCase("enabled > true")]
        [TestCase("label <= \"alpha\"")]
        [TestCase("value >= null")]
        public void Parse_WhenNonNumericLiteralUsesOrderingOperator_ReturnsOperatorError(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.Condition, Is.Null);
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo("--hit-when ordering operators require a numeric literal."));
        }

        /// <summary>
        /// Verifies numeric primitive values compare through invariant double promotion.
        /// </summary>
        [Test]
        public void Evaluate_WhenNumericPrimitiveValuesMeetCondition_MatchesAcrossNumericTypes()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("value >= 2.5");
            UloopPausePointHitWhenEvaluation integerEvaluation = condition.Evaluate(CreateEntries("value", 3), isMainThread: true);
            UloopPausePointHitWhenEvaluation floatEvaluation = condition.Evaluate(CreateEntries("value", 3f), isMainThread: true);
            UloopPausePointHitWhenEvaluation doubleEvaluation = condition.Evaluate(CreateEntries("value", 3d), isMainThread: true);
            UloopPausePointHitWhenEvaluation nonMatchEvaluation = condition.Evaluate(CreateEntries("value", 2), isMainThread: true);

            Assert.That(integerEvaluation.Matched, Is.True);
            Assert.That(integerEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(floatEvaluation.Matched, Is.True);
            Assert.That(floatEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(doubleEvaluation.Matched, Is.True);
            Assert.That(doubleEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(nonMatchEvaluation.Matched, Is.False);
            Assert.That(nonMatchEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies boolean comparisons require and compare Boolean captured values.
        /// </summary>
        [Test]
        public void Evaluate_WhenBooleanValueMatchesCondition_ReturnsMatch()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("enabled != false");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("enabled", true), isMainThread: true);

            Assert.That(evaluation.Matched, Is.True);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies string comparisons use ordinal matching rather than case-insensitive matching.
        /// </summary>
        [Test]
        public void Evaluate_WhenStringComparisonDiffersByCase_DoesNotMatch()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("state == \"ready\"");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("state", "Ready"), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies null conditions compare only whether the captured value is null.
        /// </summary>
        [Test]
        public void Evaluate_WhenNullValueMatchesNullLiteral_ReturnsMatch()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("value == null");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("value", null), isMainThread: true);

            Assert.That(evaluation.Matched, Is.True);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies destroyed Unity objects use Unity fake-null semantics for null conditions.
        /// </summary>
        [Test]
        public void Evaluate_WhenUnityObjectWasDestroyed_MatchesNullLiteral()
        {
            ScriptableObject destroyedObject = ScriptableObject.CreateInstance<ScriptableObject>();
            Object.DestroyImmediate(destroyedObject);
            UloopPausePointHitWhenCondition condition = ParseCondition("value == null");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("value", destroyedObject), isMainThread: true);

            Assert.That(evaluation.Matched, Is.True);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies every numeric comparison operator distinguishes matching and non-matching values.
        /// </summary>
        [TestCase("value == 5", 5, true, 4, false)]
        [TestCase("value != 5", 4, true, 5, false)]
        [TestCase("value > 5", 6, true, 5, false)]
        [TestCase("value >= 5", 5, true, 4, false)]
        [TestCase("value < 5", 4, true, 5, false)]
        [TestCase("value <= 5", 5, true, 6, false)]
        public void Evaluate_WhenNumericOperatorIsUsed_ReturnsExpectedMatchStates(
            string expression,
            int matchingValue,
            bool expectedMatch,
            int nonMatchingValue,
            bool expectedNonMatch)
        {
            UloopPausePointHitWhenCondition condition = ParseCondition(expression);
            UloopPausePointHitWhenEvaluation matchingEvaluation = condition.Evaluate(CreateEntries("value", matchingValue), isMainThread: true);
            UloopPausePointHitWhenEvaluation nonMatchingEvaluation = condition.Evaluate(CreateEntries("value", nonMatchingValue), isMainThread: true);

            Assert.That(matchingEvaluation.Matched, Is.EqualTo(expectedMatch));
            Assert.That(matchingEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(nonMatchingEvaluation.Matched, Is.EqualTo(expectedNonMatch));
            Assert.That(nonMatchingEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies a missing captured variable returns an evaluation error instead of throwing.
        /// </summary>
        [Test]
        public void Evaluate_WhenVariableIsMissing_ReturnsLookupError()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("value == 1");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(new List<UloopPausePointCapturedVariableEntry>(), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(
                evaluation.ErrorMessage,
                Is.EqualTo("--hit-when could not find variable 'value' in the captured frame."));
        }

        /// <summary>
        /// Verifies Boolean conditions report a type error for non-Boolean captured values.
        /// </summary>
        [Test]
        public void Evaluate_WhenBooleanConditionReceivesNonBooleanValue_ReturnsTypeError()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("enabled == true");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("enabled", "true"), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(
                evaluation.ErrorMessage,
                Is.EqualTo("--hit-when expected variable 'enabled' to be Boolean."));
        }

        /// <summary>
        /// Verifies numeric conditions reject non-numeric primitive values such as char.
        /// </summary>
        [Test]
        public void Evaluate_WhenNumericConditionReceivesChar_ReturnsTypeError()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("value > 1");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("value", '1'), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(
                evaluation.ErrorMessage,
                Is.EqualTo("--hit-when expected variable 'value' to be a numeric primitive."));
        }

        /// <summary>
        /// Verifies string conditions report a type error for non-string captured values.
        /// </summary>
        [Test]
        public void Evaluate_WhenStringConditionReceivesNonStringValue_ReturnsTypeError()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("state == \"ready\"");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("state", 1), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(
                evaluation.ErrorMessage,
                Is.EqualTo("--hit-when expected variable 'state' to be String."));
        }

        /// <summary>
        /// Verifies the synthetic this entry is available as a valid condition name.
        /// </summary>
        [Test]
        public void Evaluate_WhenThisEntryMatchesNullLiteral_ReturnsMatch()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("this == null");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("this", null), isMainThread: true);

            Assert.That(evaluation.Matched, Is.True);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies a name condition tells two objects apart, and reads a component's name from its GameObject.
        /// </summary>
        [Test]
        public void Evaluate_WhenConditionNamesAnObject_MatchesOnlyThatObject()
        {
            GameObject player = new GameObject("Player");
            GameObject enemy = new GameObject("Enemy");
            try
            {
                UloopPausePointHitWhenCondition condition = ParseCondition("this.name == 'Player'");
                UloopPausePointHitWhenEvaluation objectEvaluation = condition.Evaluate(CreateEntries("this", player), isMainThread: true);
                UloopPausePointHitWhenEvaluation componentEvaluation = condition.Evaluate(CreateEntries("this", player.transform), isMainThread: true);
                UloopPausePointHitWhenEvaluation otherEvaluation = condition.Evaluate(CreateEntries("this", enemy.transform), isMainThread: true);

                Assert.That(objectEvaluation.Matched, Is.True);
                Assert.That(componentEvaluation.Matched, Is.True);
                Assert.That(otherEvaluation.Matched, Is.False);
                Assert.That(otherEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(enemy);
            }
        }

        /// <summary>
        /// Verifies a missing or destroyed object has no name: it never equals one, without an error that
        /// would let the hit through.
        /// </summary>
        [TestCase("target.name == 'Player'", false)]
        [TestCase("target.name != 'Player'", true)]
        public void Evaluate_WhenNamedObjectIsGone_ComparesAsNoName(string expression, bool expectedMatch)
        {
            GameObject destroyedObject = new GameObject("Player");
            Object.DestroyImmediate(destroyedObject);
            UloopPausePointHitWhenCondition condition = ParseCondition(expression);
            UloopPausePointHitWhenEvaluation nullEvaluation = condition.Evaluate(CreateEntries("target", null), isMainThread: true);
            UloopPausePointHitWhenEvaluation destroyedEvaluation = condition.Evaluate(CreateEntries("target", destroyedObject), isMainThread: true);

            Assert.That(nullEvaluation.Matched, Is.EqualTo(expectedMatch));
            Assert.That(nullEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(destroyedEvaluation.Matched, Is.EqualTo(expectedMatch));
            Assert.That(destroyedEvaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        /// <summary>
        /// Verifies a name condition on a value that is no Unity object reports a type error.
        /// </summary>
        [Test]
        public void Evaluate_WhenNamedValueIsNotAUnityObject_ReturnsTypeError()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("state.name == 'ready'");
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("state", "ready"), isMainThread: true);

            Assert.That(evaluation.Matched, Is.False);
            Assert.That(
                evaluation.ErrorMessage,
                Is.EqualTo("--hit-when expected variable 'state' to be a Unity object, because it reads 'state.name'."));
        }

        /// <summary>
        /// Verifies a name condition off the main thread, where Unity refuses to give an object's name,
        /// returns an evaluation error instead of throwing into the game's code.
        /// </summary>
        [Test]
        public void Evaluate_WhenObjectNameIsReadOffTheMainThread_ReturnsThreadError()
        {
            GameObject player = new GameObject("Player");
            try
            {
                UloopPausePointHitWhenCondition condition = ParseCondition("this.name == 'Player'");
                UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(CreateEntries("this", player), isMainThread: false);

                Assert.That(evaluation.Matched, Is.False);
                Assert.That(
                    evaluation.ErrorMessage,
                    Is.EqualTo("--hit-when cannot read 'this.name' here: the line ran off Unity's main thread."));
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        /// <summary>
        /// Verifies duplicate names use the first captured entry, preserving collector precedence.
        /// </summary>
        [Test]
        public void Evaluate_WhenVariableNameIsDuplicated_UsesFirstCapturedEntry()
        {
            UloopPausePointHitWhenCondition condition = ParseCondition("score == 1");
            List<UloopPausePointCapturedVariableEntry> entries = new List<UloopPausePointCapturedVariableEntry>
            {
                new UloopPausePointCapturedVariableEntry("score", UloopCapturedVariableScope.Local, 1),
                new UloopPausePointCapturedVariableEntry("score", UloopCapturedVariableScope.InstanceField, 2),
            };
            UloopPausePointHitWhenEvaluation evaluation = condition.Evaluate(entries, isMainThread: true);

            Assert.That(evaluation.Matched, Is.True);
            Assert.That(evaluation.ErrorMessage, Is.EqualTo(string.Empty));
        }

        // Keeps test setup concise while preserving the same local scope used by collected variables.
        private static List<UloopPausePointCapturedVariableEntry> CreateEntries(string name, object value)
        {
            return new List<UloopPausePointCapturedVariableEntry>
            {
                new UloopPausePointCapturedVariableEntry(name, UloopCapturedVariableScope.Local, value),
            };
        }

        // Fails immediately when a parser test accidentally exercises an invalid expression.
        private static UloopPausePointHitWhenCondition ParseCondition(string expression)
        {
            UloopPausePointHitWhenParseResult result = UloopPausePointHitWhenCondition.Parse(expression);

            Assert.That(result.ErrorMessage, Is.EqualTo(string.Empty));
            Assert.That(result.Condition, Is.Not.Null);
            return result.Condition;
        }
    }
}
