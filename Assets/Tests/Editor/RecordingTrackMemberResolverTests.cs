using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which component types and member chains a --track spec may read, decided from metadata only.
    /// </summary>
    public sealed class RecordingTrackMemberResolverTests
    {
        private RecordingTrackTypeCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = new RecordingTrackTypeCatalog(
                new List<Type>
                {
                    typeof(RecordingTrackFixture),
                    typeof(RecordingTrackHidingFixture),
                    typeof(RecordingTrackClosedGenericFixture),
                    typeof(RecordingTrackOuterFixture.Inner),
                    typeof(TrackDuplicateA.RecordingTrackDuplicate),
                    typeof(TrackDuplicateB.RecordingTrackDuplicate),
                    typeof(Transform),
                    typeof(Rigidbody),
                    typeof(Rigidbody2D),
                    typeof(CanvasGroup),
                    typeof(Camera)
                },
                AppDomain.CurrentDomain.GetAssemblies());
        }

        private RecordingTrackBindingResult Resolve(string text)
        {
            RecordingTrackSpecParseResult parsed = RecordingTrackSpecParser.Parse(text);
            Assert.That(parsed.Error, Is.Null, "the spec itself must parse");
            return RecordingTrackMemberResolver.Resolve(parsed.Spec, _catalog);
        }

        /// <summary>
        /// What: a public float field resolves and reports the number value kind.
        /// </summary>
        [Test]
        public void Resolve_PublicFloatField_IsNumber()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackFixture.Speed");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Binding.TargetType, Is.EqualTo(typeof(RecordingTrackFixture)));
            Assert.That(result.Binding.ValueKind, Is.EqualTo(RecordingTrackValueKind.Number));
        }

        /// <summary>
        /// What: a private field declared on a base class is found by walking base types.
        /// </summary>
        [Test]
        public void Resolve_PrivateBaseField_IsFound()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackFixture._baseHp");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Binding.ValueKind, Is.EqualTo(RecordingTrackValueKind.Integer));
        }

        /// <summary>
        /// What: each scalar terminal type maps to its value kind.
        /// </summary>
        [TestCase("P:RecordingTrackFixture.BigNumber", "Integer")]
        [TestCase("P:RecordingTrackFixture.Ratio", "Number")]
        [TestCase("P:RecordingTrackFixture.Grounded", "Bool")]
        [TestCase("P:RecordingTrackFixture.Title", "String")]
        [TestCase("P:RecordingTrackFixture.Mode", "Enum")]
        [TestCase("P:RecordingTrackFixture.Offset.y", "Number")]
        [TestCase("P:RecordingTrackFixture.Stats.Next.Level", "Integer")]
        public void Resolve_ScalarTerminal_MapsValueKind(string text, string expected)
        {
            RecordingTrackBindingResult result = Resolve(text);

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Binding.ValueKind.ToString(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: allowlisted engine properties resolve, including both spellings of Rigidbody velocity that exist in this Editor.
        /// </summary>
        [TestCase("P:Transform.position.y")]
        [TestCase("P:Transform.localEulerAngles.z")]
        [TestCase("P:Rigidbody2D.velocity.y")]
        [TestCase("P:Rigidbody.angularVelocity.x")]
        [TestCase("P:CanvasGroup.alpha")]
        [TestCase("P:GameObject.activeSelf")]
        [TestCase("P:RecordingTrackFixture.enabled")]
        public void Resolve_AllowlistedEngineProperty_IsAccepted(string text)
        {
            RecordingTrackBindingResult result = Resolve(text);

            Assert.That(result.Error, Is.Null);
        }

        /// <summary>
        /// What: linearVelocity is accepted exactly when this Editor's Rigidbody2D declares it, and rejected otherwise.
        /// </summary>
        [Test]
        public void Resolve_LinearVelocity_FollowsEditorVersion()
        {
            bool exists = typeof(Rigidbody2D).GetProperty("linearVelocity") != null;

            RecordingTrackBindingResult result = Resolve("P:Rigidbody2D.linearVelocity.y");

            Assert.That(result.Error == null, Is.EqualTo(exists));
        }

        /// <summary>
        /// What: getters outside the allowlist are refused, engine ones included, without being invoked.
        /// </summary>
        [TestCase("P:RecordingTrackFixture.UserProperty", "property")]
        [TestCase("P:RecordingTrackFixture.BaseProperty", "property")]
        [TestCase("P:Camera.fieldOfView", "property")]
        [TestCase("P:Transform.childCount", "property")]
        public void Resolve_NonAllowlistedProperty_IsRejected(string text, string expectedFragment)
        {
            RecordingTrackBindingResult result = Resolve(text);

            Assert.That(result.Binding, Is.Null);
            Assert.That(result.Error, Does.Contain(expectedFragment));
        }

        /// <summary>
        /// What: a property that hides a base field of the same name is rejected rather than silently reading the base field.
        /// </summary>
        [Test]
        public void Resolve_PropertyHidingBaseField_IsRejected()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackHidingFixture._baseHp");

            Assert.That(result.Binding, Is.Null);
            Assert.That(result.Error, Does.Contain("property"));
        }

        /// <summary>
        /// What: members the tracker must never read are rejected with a reason.
        /// </summary>
        [TestCase("P:RecordingTrackFixture.StaticValue", "static")]
        [TestCase("P:RecordingTrackFixture.Item", "indexer")]
        [TestCase("P:RecordingTrackFixture.Jump", "field")]
        [TestCase("P:RecordingTrackFixture.Missing", "no field")]
        [TestCase("P:RecordingTrackFixture.Boxed", "type")]
        [TestCase("P:RecordingTrackFixture.Shape.x", "interface")]
        [TestCase("P:RecordingTrackFixture.Money", "decimal")]
        [TestCase("P:RecordingTrackFixture.Letter", "type")]
        [TestCase("P:RecordingTrackFixture.Offset", "Vector3")]
        [TestCase("P:RecordingTrackFixture.Speed.x", "float")]
        public void Resolve_ForbiddenMember_IsRejected(string text, string expectedFragment)
        {
            RecordingTrackBindingResult result = Resolve(text);

            Assert.That(result.Binding, Is.Null);
            Assert.That(result.Error, Does.Contain(expectedFragment));
        }

        /// <summary>
        /// What: a simple name shared by two component types is rejected and lists both full names.
        /// </summary>
        [Test]
        public void Resolve_AmbiguousSimpleName_ListsCandidates()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackDuplicate.Value");

            Assert.That(result.Binding, Is.Null);
            Assert.That(result.Error, Does.Contain("TrackDuplicateA.RecordingTrackDuplicate"));
            Assert.That(result.Error, Does.Contain("TrackDuplicateB.RecordingTrackDuplicate"));
        }

        /// <summary>
        /// What: a bracketed reflection name picks one of the duplicates and a nested type by its plus form.
        /// </summary>
        [Test]
        public void Resolve_QualifiedName_ResolvesDuplicateAndNestedTypes()
        {
            string assembly = typeof(RecordingTrackFixture).Assembly.GetName().Name;

            RecordingTrackBindingResult duplicate = Resolve(
                $"P:[io.github.hatayama.UnityCliLoop.Tests.Editor.TrackDuplicateB.RecordingTrackDuplicate, {assembly}].Value");
            RecordingTrackBindingResult nested = Resolve(
                $"P:[io.github.hatayama.UnityCliLoop.Tests.Editor.RecordingTrackOuterFixture+Inner, {assembly}].Depth");

            Assert.That(duplicate.Error, Is.Null);
            Assert.That(duplicate.Binding.TargetType, Is.EqualTo(typeof(TrackDuplicateB.RecordingTrackDuplicate)));
            Assert.That(nested.Error, Is.Null);
            Assert.That(nested.Binding.TargetType, Is.EqualTo(typeof(RecordingTrackOuterFixture.Inner)));
        }

        /// <summary>
        /// What: a simple name also finds a nested component type.
        /// </summary>
        [Test]
        public void Resolve_SimpleNameOfNestedType_IsFound()
        {
            RecordingTrackBindingResult result = Resolve("P:Inner.Depth");

            Assert.That(result.Error, Is.Null);
            Assert.That(result.Binding.TargetType, Is.EqualTo(typeof(RecordingTrackOuterFixture.Inner)));
        }

        /// <summary>
        /// What: type names that cannot be used are rejected: unknown, unloaded assembly, or not a component.
        /// </summary>
        [TestCase("P:NoSuchComponent.x", "no component type")]
        [TestCase("P:[Some.Type, NotLoadedAssembly].x", "not loaded")]
        [TestCase("P:[System.String, mscorlib].Length", "Component")]
        public void Resolve_UnusableType_IsRejected(string text, string expectedFragment)
        {
            RecordingTrackBindingResult result = Resolve(text);

            Assert.That(result.Binding, Is.Null);
            Assert.That(result.Error, Does.Contain(expectedFragment));
        }

        /// <summary>
        /// What: a non-generic component deriving from a generic base is accepted, including the field the base declares.
        /// </summary>
        [Test]
        public void Resolve_ComponentWithGenericBase_IsAccepted()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackClosedGenericFixture.Value");

            Assert.That(result.Error, Is.Null);
        }

        /// <summary>
        /// What: the binding lists one resolved member per spec member, in order.
        /// </summary>
        [Test]
        public void Resolve_Chain_KeepsOneStepPerMember()
        {
            RecordingTrackBindingResult result = Resolve("P:RecordingTrackFixture.Stats.Next.Level");

            Assert.That(result.Binding.Steps.Count, Is.EqualTo(3));
            Assert.That(result.Binding.Steps[2].Name, Is.EqualTo("Level"));
            Assert.That(result.Binding.Steps[0], Is.InstanceOf<FieldInfo>());
        }
    }
}
