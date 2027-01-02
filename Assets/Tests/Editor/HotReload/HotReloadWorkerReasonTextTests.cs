using System;
using System.Collections.Generic;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for the one place that turns a worker reason code into English. The
    /// expected sentences are literal copies of what the worker used to send over the wire, so a
    /// failure here means a response string changed for the user.
    /// </summary>
    public class HotReloadWorkerReasonTextTests
    {
        // The fragment used as a detail below; its own sentence is pinned by its own case.
        private static readonly string[] NoArgs = new string[0];

        private const string GenericMethodFragment = "inaccessible generic method calls are not rewritten.";

        // The sentences every internal-member reason has between its lead and its next step.
        private const string UnpassedInternalMemberRule =
            "Hot reload patches a use of such a member only where it is a field, a property or a method call "
            + "written with its receiver ('this.Name', 'Type.Name', 'value.Name') in the method's own statements: "
            + "not a bare name, a method passed as a delegate, or a use inside a lambda, local function, query, "
            + "iterator or async method, or in a body patched through a delegating shim. A lambda, local function "
            + "or query that works with a value hot reload could not resolve, such as the member's result, keeps "
            + "the whole body out as well. ";

        /// <summary>
        /// What: every reason code has a byte-match case below, so a code added without a
        /// sentence - or a case left behind after a code was removed - fails here.
        /// </summary>
        [Test]
        public void RenderCases_CoverEveryReasonCode()
        {
            HashSet<string> declared = new HashSet<string>(
                Enum.GetNames(typeof(HotReloadWorkerReasonCode)),
                StringComparer.Ordinal);
            HashSet<string> covered = new HashSet<string>(StringComparer.Ordinal);
            foreach (TestCaseData testCase in RenderCases())
            {
                covered.Add((string)testCase.Arguments[0]);
            }

            List<string> missing = new List<string>(declared);
            missing.RemoveAll(covered.Contains);
            missing.Sort(StringComparer.Ordinal);
            List<string> unknown = new List<string>(covered);
            unknown.RemoveAll(declared.Contains);
            unknown.Sort(StringComparer.Ordinal);

            Assert.That(
                missing,
                Is.Empty,
                "reason codes with no expected sentence: " + string.Join(", ", missing));
            Assert.That(
                unknown,
                Is.Empty,
                "expected sentences for codes that no longer exist: " + string.Join(", ", unknown));
        }

        /// <summary>
        /// What: each reason code renders the exact sentence the worker used to send.
        /// </summary>
        [TestCaseSource(nameof(RenderCases))]
        public void Render_ReasonCode_ProducesTheWireSentence(
            string codeName,
            string[] args,
            string detailCodeName,
            string[] detailArgs,
            string expected)
        {
            TransformWorkerReasonDto reason = BuildReason(codeName, args);
            reason.detail = detailCodeName == null ? null : BuildReason(detailCodeName, detailArgs);

            Assert.That(HotReloadWorkerReasonText.Render(reason), Is.EqualTo(expected));
        }

        // The code is passed by name because the enum is internal to the package and a public
        // test signature cannot name it.
        private static TransformWorkerReasonDto BuildReason(string codeName, string[] args)
        {
            return new TransformWorkerReasonDto
            {
                code = (HotReloadWorkerReasonCode)Enum.Parse(typeof(HotReloadWorkerReasonCode), codeName),
                args = args
            };
        }

        /// <summary>
        /// What: rendering a null reason fails fast instead of producing an empty sentence.
        /// </summary>
        [Test]
        public void Render_NullReason_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => HotReloadWorkerReasonText.Render(null));
        }

        /// <summary>
        /// What: a reason whose argument count does not match its sentence fails fast.
        /// </summary>
        [Test]
        public void Render_ArgumentCountMismatch_Throws()
        {
            TransformWorkerReasonDto reason = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.IntroducedTypeGeneric,
                args = new[] { "A0", "A1" }
            };

            Assert.Throws<ArgumentException>(() => HotReloadWorkerReasonText.Render(reason));
        }

        /// <summary>
        /// What: a detail attached to a reason that does not compose fails fast rather than
        /// being appended to a sentence that has no place for it.
        /// </summary>
        [Test]
        public void Render_DetailOnANonComposingCode_Throws()
        {
            TransformWorkerReasonDto reason = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.IntroducedTypeGeneric,
                args = new[] { "Example.Type" },
                detail = new TransformWorkerReasonDto
                {
                    code = HotReloadWorkerReasonCode.IntroducedTypeSymbolUnresolved
                }
            };

            Assert.Throws<ArgumentException>(() => HotReloadWorkerReasonText.Render(reason));
        }

        /// <summary>
        /// What: a reason that only ever appears with a detail fails fast when it arrives alone,
        /// because its sentence would otherwise end in the middle.
        /// </summary>
        [Test]
        public void Render_MissingRequiredDetail_Throws()
        {
            TransformWorkerReasonDto reason = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.EventAccessorRewriteUnavailable
            };

            Assert.Throws<ArgumentException>(() => HotReloadWorkerReasonText.Render(reason));
        }

        /// <summary>
        /// What: the added-method variant of the detail-required contract fails fast on its own,
        /// so weakening only that template is caught instead of being covered by the event one.
        /// </summary>
        [Test]
        public void Render_AddedMethodInaccessibleAccessWithoutDetail_Throws()
        {
            TransformWorkerReasonDto reason = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.AddedMethodInaccessibleAccessNoRewrite
            };

            Assert.Throws<ArgumentException>(() => HotReloadWorkerReasonText.Render(reason));
        }

        /// <summary>
        /// What: a sentence that takes no values renders the same whether args is null or empty.
        /// </summary>
        [Test]
        public void Render_NullArgs_IsTreatedAsNoArguments()
        {
            TransformWorkerReasonDto withNull = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.IntroducedTypeSymbolUnresolved
            };
            TransformWorkerReasonDto withEmpty = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.IntroducedTypeSymbolUnresolved,
                args = Array.Empty<string>()
            };

            Assert.That(
                HotReloadWorkerReasonText.Render(withNull),
                Is.EqualTo(HotReloadWorkerReasonText.Render(withEmpty)));
        }

        private static IEnumerable<TestCaseData> RenderCases()
        {
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformNoBody,
                NoArgs,
                "Methods without a body (abstract/extern) are skipped.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBodylessNotCompared,
                NoArgs,
                "Has no body, so there is nothing to patch. It could not be compared with the compiled source, "
                + "so a change to its default values, attributes or parameter names cannot be detected; "
                + "run 'uloop compile' only if you made one.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBaseMemberCall,
                NoArgs,
                "Uses base. for something other than a direct call to a base method (a base property, indexer, "
                + "event, or method group); C# cannot express that outside the type, so run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBaseCallOutsideOwnStatements,
                NoArgs,
                "Calls a base method from a lambda, local function, query, async or iterator body, a property "
                + "accessor, a member or type hot reload added, or a body patched through a delegating shim; "
                + "hot reload applies a base call only in a compiled method's own statements. Move the call "
                + "there, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBaseCallArgumentShape,
                NoArgs,
                "Calls a generic or ref-returning base method, or one with a params parameter or a pointer type "
                + "in its signature, or passes named or omitted optional arguments to a base method; for named or "
                + "omitted arguments write every argument positionally, otherwise run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBaseCallTargetNotCompiled,
                NoArgs,
                "Calls a base method the compiled assembly does not hold yet (added or re-signatured since the "
                + "last compile); run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformBaseCallAmbiguousTarget,
                NoArgs,
                "Calls a base method whose type declares another method with the same name and the same "
                + "parameter types once type arguments are filled in; hot reload cannot tell the two apart, so "
                + "run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformClosureInaccessibleAccess,
                NoArgs,
                "Lambda, local-function, or query-expression bodies that access private/internal members "
                + "are skipped (closure methods JIT-compile normally and fail accessibility checks).");
            yield return DetailCase(
                HotReloadWorkerReasonCode.MethodTransformClosureInaccessibleAccess,
                NoArgs,
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                "Lambda, local-function, or query-expression bodies that access private/internal members "
                + "are skipped (closure methods JIT-compile normally and fail accessibility checks)."
                + " Accessor rewrite unavailable: " + GenericMethodFragment);
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformAsyncIteratorInaccessibleAccess,
                NoArgs,
                "Async or iterator methods whose bodies access private/internal members are skipped "
                + "(state-machine MoveNext JIT-compiles normally and fails accessibility checks).");
            yield return DetailCase(
                HotReloadWorkerReasonCode.MethodTransformAsyncIteratorInaccessibleAccess,
                NoArgs,
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                "Async or iterator methods whose bodies access private/internal members are skipped "
                + "(state-machine MoveNext JIT-compiles normally and fails accessibility checks)."
                + " Accessor rewrite unavailable: " + GenericMethodFragment);
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformPartialOtherPartChanged,
                new[] { "Assets/Scripts/Presenter.Other.cs" },
                "Another part of this partial type changed since the last compile "
                + "(Assets/Scripts/Presenter.Other.cs), so hot reload cannot bind this method against the "
                + "compiled type. Pass that file with --files too, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformPartialOtherPartsUnverified,
                NoArgs,
                "The other parts of this partial type could not be checked against the last compile "
                + "(no source snapshot for the assembly, or too many changed files to scan), so hot reload "
                + "cannot bind this method against the compiled type. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformPartialBodyUnbound,
                new[] { "CS0103: The name '_generated' does not exist in the current context" },
                "CS0103: The name '_generated' does not exist in the current context. None of this partial "
                + "type's source files known to hot reload declares that name: a part generated at compile "
                + "time is not visible to it, and a file added since the last compile must be passed with "
                + "--files. Otherwise run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberOutOfReach,
                new[] { "CS0117: 'Host' does not contain a definition for 'Value'", "'Host'", "'Value'" },
                "'Value' is internal to 'Host', whose source this reload was not given (CS0117: 'Host' does not "
                + "contain a definition for 'Value'). " + UnpassedInternalMemberRule + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberBareName,
                new[] { "CS0103: The name 'Value' does not exist in the current context", "'Host'", "'Value'" },
                "'Value' is internal to 'Host', whose source this reload was not given (CS0103: The name 'Value' "
                + "does not exist in the current context). " + UnpassedInternalMemberRule
                + "Qualify the bare name with 'this.' or the type name, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberInsideClosure,
                new[] { "CS0117: 'Host' does not contain a definition for 'Value'", "'Host'", "'Value'" },
                "'Value' is internal to 'Host', whose source this reload was not given (CS0117: 'Host' does not "
                + "contain a definition for 'Value'). " + UnpassedInternalMemberRule
                + "Move the use out of the lambda, local function or query, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformStructHost,
                NoArgs,
                "Struct (value type) methods are skipped; byref instance transplant is unverified. "
                + "Leave the struct's methods as they are and put the new logic at the call site or in a "
                + "non-struct helper, or run 'uloop compile' to change the struct.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformGenericMethodOrType,
                NoArgs,
                "Generic methods and methods inside generic types cannot be safely patched with Harmony. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUnsafeCode,
                NoArgs,
                "Methods and accessors that need an unsafe context (pointers, function pointers, fixed "
                + "statements, or unsafe blocks) are skipped; the patch is compiled without unsafe code. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUseResolvesToHiddenMember,
                new[] { "Targets.Pick(ArraySegment<int>)" },
                "The patch could use 'Targets.Pick(ArraySegment<int>)' here instead of the member Unity's "
                + "compiler uses: the patch is compiled against a copy of the assembly where every member is "
                + "public, so 'Targets.Pick(ArraySegment<int>)', which this code cannot reach, takes part in "
                + "choosing the member. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformWidenedMemberUse,
                new[] { "Ns.Host.Count" },
                "Uses 'Ns.Host.Count', which this edit makes visible to other assemblies, in code that runs in "
                + "one: a lambda, a local function, an async or iterator body, a member hot reload added, or a "
                + "body patched as a whole there, such as one that raises or reads an event. The running one keeps "
                + "the visibility of the last compile, so the use would fail. Leave its modifier as it was until "
                + "the next compile, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformHiddenOperatorUse,
                new[] { "Ns.Amount" },
                "Uses an operator or a conversion of 'Ns.Amount', which is not visible to other assemblies, in code "
                + "that runs in one: a lambda, a local function, an async or iterator body, a member hot reload "
                + "added, or a body patched as a whole there, such as one that raises or reads an event. Use it in "
                + "the own statements of another method and pass the result, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformUnimplementedPartialCall,
                new[] { "Ns.Host.OnChanged()" },
                "Calls the partial method 'Ns.Host.OnChanged()', whose implementation hot reload does not find in "
                + "the edited source. Without one the compiler leaves such a call out, and hot reload does not. "
                + "Leave the call out of the edit, implement the method, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformExplicitInterfaceImplementation,
                NoArgs,
                "Explicit interface implementations the compiled assembly does not hold yet, and accessors "
                + "of explicit interface indexers, are skipped. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformInitAccessorWritesInitOnlyMember,
                NoArgs,
                "Init accessors that assign a readonly field or an init-only property are skipped; the patch "
                + "is compiled outside the type, where only the type's own constructors and init accessors "
                + "may assign them. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformSiblingBodyBindsCompiledType,
                new[] { "CS1061: 'Host' does not contain a definition for 'Hit'", "'Host'", "'Assets/Host.cs'" },
                "This file was brought back to re-bind its active patches, but this method's body no longer "
                + "binds here (CS1061: 'Host' does not contain a definition for 'Hit'): it uses a member of "
                + "'Host' that this reload was not given the source of. Any earlier patch of this method stays "
                + "active. Pass 'Assets/Host.cs' to --files together with this file, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.MethodTransformSiblingBodyUnbound,
                new[] { "CS0103: The name 'Missing' does not exist" },
                "This file was brought back to re-bind its active patches, but this method's body no longer "
                + "binds here (CS0103: The name 'Missing' does not exist), so it is skipped rather than failed; "
                + "any earlier patch of it stays active. Pass the file that declares the missing name to --files "
                + "together with this file, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodVirtualOrAbstract,
                NoArgs,
                "Added virtual, override, or abstract methods are skipped; the loaded type has no vtable slot. "
                + "Run 'uloop compile' to add the method.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodGeneric,
                NoArgs,
                "Added generic methods are skipped; hot reload cannot emit a typed shim for them. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodSignatureTypeUnresolved,
                new[] { "Missing<T>" },
                "The method signature names a type the hot-reload compilation could not resolve "
                + "('Missing<T>'), so hot reload cannot tell whether this method already exists "
                + "in the compiled assembly. If the type is declared in another file of this edit, pass "
                + "that file with --files too; otherwise run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupReference,
                new[] { "Helper", " (such as 'a => Helper(a)')" },
                "Methods that capture the added method 'Helper' as a method group or delegate are "
                + "skipped; the shim signature does not match. A call is rewritten, so wrapping the "
                + "method group in a lambda that calls it (such as 'a => Helper(a)') keeps hot "
                + "reloading; otherwise run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupSubscription,
                new[] { "Helper", " (such as 'a => Helper(a)')" },
                "Subscribing the added method 'Helper' as a method group is skipped; the shim "
                + "signature does not match. Subscribe a lambda that calls it instead (such as "
                + "'a => Helper(a)'); to remove it later, keep that lambda in an added field and use "
                + "'-=' with the same field. Otherwise run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupUnsubscription,
                new[] { "Helper" },
                "Removing the added method 'Helper' as a method group with '-=' is skipped; the shim "
                + "signature does not match, and a lambda there would remove a different delegate. "
                + "Subscribe through a delegate kept in an added field and '-=' that same field, or "
                + "run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodConditionalAccess,
                NoArgs,
                "Added-method calls through conditional access are skipped; there is no rewrite shape. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMemberCalledByTheCompiler,
                new[] { "Outer.Inner.GetEnumerator()" },
                "Uses the added member 'Outer.Inner.GetEnumerator()' through syntax that leaves the call "
                + "to the compiler, such as 'foreach' or a deconstruction; hot reload redirects only calls "
                + "that the source names. Call it by name in a method body, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMemberOnAValueOfTheLastCompile,
                new[] { "Outer.Inner.Add(int)" },
                "Uses the added member 'Outer.Inner.Add(int)' with a value from code that this reload was not "
                + "given, where a member of the last compile would run in its place. Assign the value to a "
                + "variable declared with the edited class, not with 'var', and use that variable, calling a "
                + "method by its name, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall,
                new[] { "Outer.Inner.Ping()" },
                "Calls the added method 'Outer.Inner.Ping()', which this reload skipped; the Skipped row "
                + "for that member names the fix. Apply it and rerun; run 'uloop compile' only if that "
                + "row asks for it.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodTypeNotIntroduced,
                NoArgs,
                "Declared on a type that is not in the compiled assembly and was not introduced by this "
                + "run. Run 'uloop compile'; when the file's introduced-type diagnostics name this type, "
                + "that line gives the reason it was not introduced.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodInterfaceMember,
                NoArgs,
                "Interface members are not patchable. Run 'uloop compile'.");
            yield return DetailCase(
                HotReloadWorkerReasonCode.AddedMethodInaccessibleAccessNoRewrite,
                NoArgs,
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                "Added methods whose bodies access private/internal members are skipped when the access "
                + "has no accessor rewrite (the added method JIT-compiles normally and fails accessibility "
                + "checks). Accessor rewrite unavailable: " + GenericMethodFragment
                + " Run 'uloop compile' to keep the code as written.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodNotForwardedUnityMessageNeedsCompile,
                new[] { "OnEnable" },
                "The added 'OnEnable' is a Unity message that hot reload does not forward (Awake, "
                + "OnEnable, OnDisable, OnDestroy, and the editor-only messages), so no rewrite of its "
                + "body would make the engine call it. Run 'uloop compile' to have Unity invoke it.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodBodyUnbound,
                new[] { "CS1503: Argument 1: cannot convert" },
                "The added member's body could not be fully bound in the hot-reload compilation "
                + "(CS1503: Argument 1: cannot convert); hot reload cannot verify a member it cannot bind, "
                + "so it is skipped. If the name is declared in a new file, pass that file to --files too "
                + "(new files are not selected automatically). If the name is generated at compile time, "
                + "for example by a source generator, hot reload cannot see it: run 'uloop compile'. "
                + "Also run 'uloop compile' if it still does not bind.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodBodyBindsCompiledSignature,
                new[] { "CS1503: Argument 1: cannot convert", "'Example.Payload'", "'Example.Registry'", "'Assets/Registry.cs'" },
                "The added member's body could not be fully bound in the hot-reload compilation "
                + "(CS1503: Argument 1: cannot convert): this reload declares 'Example.Payload' from source, "
                + "while the compiled signatures of 'Example.Registry', declared in 'Assets/Registry.cs', "
                + "still name the compiled 'Example.Payload', so it is skipped.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodCallsIntroducedMemberBoundToCompiledType,
                new[] { "CS1503: Argument 1: cannot convert", "'Example.Sink'", "'Example.Payload'", "'Assets/Payload.cs'" },
                "The added member's body could not be fully bound in the hot-reload compilation "
                + "(CS1503: Argument 1: cannot convert): the members of the introduced type 'Example.Sink' were "
                + "bound to the compiled 'Example.Payload' when that type was introduced, while this reload builds "
                + "'Example.Payload' from source ('Assets/Payload.cs'), so the 'Example.Payload' this body uses "
                + "no longer matches and it is skipped.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMethodUsesIntroducedTypeNonPublicMember,
                new[] { "Example.Helper.Secret()" },
                "Added members of other types cannot use 'Example.Helper.Secret()', a non-public member of "
                + "a type hot reload introduced: only the reloads that edit that type can bind it, so the "
                + "member would be applied on some reloads and dropped on others. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldStructHost,
                NoArgs,
                "Added fields on struct types are skipped; the store requires a reference-type instance. "
                + "Run 'uloop compile' to add the field.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldInitializerNotLiteralOrExternalStatic,
                new[] { "_cache" },
                "Added field '_cache' has an initializer that is not a literal, an externally visible static member, "
                + "or a public constructor of an externally visible compiled type (instance, host-type, or same-file "
                + "added members, object initializers, a collection "
                + "initializer on a type of the edited assembly, a member or type that this edit makes visible to "
                + "other assemblies, a nested type that this edit adds, and a type of the edited assembly with a non-public "
                + "constructor when this reload was not given its file cannot run in the shim lambda). Drop the initializer and assign the field inside the patched method "
                + "instead - an added field without an initializer applies without compiling and starts "
                + "at default(T); for a reference type, guard the assignment with "
                + "'if (_field == null) { _field = ...; }' ('??=' is not rewritable). "
                + "Or run 'uloop compile', which an added nested type needs in any case.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedMemberInitializerLeavesCallerNameOut,
                new[] { "_cache" },
                "The initializer of '_cache' leaves out the argument of a [CallerMemberName] parameter. Hot reload "
                + "runs the initializer in whichever member reads '_cache' first, so the compiler would fill in the "
                + "name of that one. Write the name out as an argument, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeNotExternallyVisible,
                NoArgs,
                "Added field type is not visible to the shim assembly. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeUnresolved,
                new[] { "Missing" },
                "Added field type 'Missing' could not be resolved; check for a missing using directive or a typo, fix the declaration, and rerun. If the type is declared in a new file, pass that file to --files too (new files are not selected automatically); run 'uloop compile' only if it still does not resolve.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldIncrementNotNumeric,
                NoArgs,
                "Increment or decrement of an added field is skipped unless the type is a numeric "
                + "primitive or enum. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldRefOutIn,
                NoArgs,
                "Added fields cannot be passed by ref, out, or in. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldConditionalAccess,
                NoArgs,
                "Conditional access to an added field ('a?.F') is skipped; the store read needs the instance. "
                + "Test 'a' for null and read 'a.F' instead, which the store rewrite handles. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldConsumedWrite,
                NoArgs,
                "The value of an assignment to an added field is consumed; the store write returns void. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldDoubleEvalReceiver,
                NoArgs,
                "Assignment to an added field or event would evaluate a receiver with possible side effects twice. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldDeconstructionTarget,
                NoArgs,
                "Deconstruction assignment to an added field is skipped; the store write cannot stand as a "
                + "deconstruction target. Assign the field in its own statement 'F = value;', which the "
                + "store rewrite handles. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldPropertyPattern,
                new[] { "A._count" },
                "Property patterns that match an added field are skipped; a pattern member name cannot be "
                + "replaced by a read of the field's store. Read 'A._count' from the matched value with a member "
                + "access outside the pattern instead ('value.A._count'), which the store rewrite handles. "
                + "Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldValueTypeMemberWrite,
                NoArgs,
                "Writes to members of an added value-type field, and instance method calls on that field, "
                + "cannot be rewritten. Copy the field into a local, change the local, and assign the whole "
                + "value back. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldUnavailableAddedField,
                new[] { "_score" },
                "Uses added field '_score' in a way hot reload cannot emit. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldCoalesceAssignment,
                new[] { "_score" },
                "'??=' on added field '_score' cannot be rewritten. "
                + "Write 'if (_score == null) { _score = ...; }' instead, or run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeChanged,
                new[] { "_score" },
                "Field '_score' has a different type in the compiled assembly. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldFieldModifiersChanged,
                new[] { "_score" },
                "Field '_score' changed its static or const modifier in the compiled assembly. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedFieldMemberKindChanged,
                new[] { "_score" },
                "Field '_score' is declared as a property or an event in the compiled assembly. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertySetOnly,
                NoArgs,
                "Added properties with only a setter are skipped; the shim requires a getter identity. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyVirtualOrAbstract,
                NoArgs,
                "Added virtual, override, abstract, or interface properties are skipped; the loaded type has no vtable slot. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyExplicitInterface,
                NoArgs,
                "Added explicit interface properties are skipped; the compiled type has no interface member slot. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyInitAccessor,
                NoArgs,
                "Added properties with init accessors are skipped; the shim cannot preserve initialization-only assignment. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyPropertyPattern,
                NoArgs,
                "Property patterns that match an added property are skipped; a pattern member name cannot "
                + "be replaced by an accessor shim call. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyGenericHostType,
                NoArgs,
                "Added properties on generic types are skipped; one accessor identity and one store entry "
                + "cannot stand for every closed instantiation. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyStructHost,
                NoArgs,
                "Added properties on struct types are skipped; the shim requires a reference-type instance. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyValueTypeUnresolved,
                new[] { "Missing" },
                "Added property type 'Missing' could not be resolved; check for a missing using directive or a typo, "
                + "fix the declaration, and rerun. If the type is declared in a new file, pass that file to --files too (new files are not selected automatically); run 'uloop compile' only if it still does not resolve.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyValueTypeNotExternallyVisible,
                NoArgs,
                "Added property type is not visible to the shim assembly. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyCompoundAssignment,
                NoArgs,
                "Compound assignment, increment, and decrement of an added property are skipped; the accessor shim cannot preserve the operation. "
                + "Rewrite it as a plain assignment statement ('X = X + 1;') to keep hot reloading. "
                + "Run 'uloop compile' to keep the code as written.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyConsumedWrite,
                NoArgs,
                "The value of an assignment to an added property is consumed; the setter shim returns void. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyNameofReference,
                NoArgs,
                "References to added properties inside nameof are skipped; the member does not exist in the compiled assembly. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyObjectInitializer,
                NoArgs,
                "Object initializers that assign added properties are skipped; the setter shim cannot rewrite the initializer. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyDeconstructionTarget,
                NoArgs,
                "Deconstruction assignment to an added property is skipped; the setter shim cannot stand as a "
                + "deconstruction target. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyConditionalAccess,
                NoArgs,
                "Conditional access to added properties is skipped; there is no rewrite shape. "
                + "Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyRefOutIn,
                NoArgs,
                "Added properties cannot be passed by ref, out, or in. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyUnavailableAddedProperty,
                NoArgs,
                "Uses an added property that hot reload cannot emit. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyAccessorExcludedFromReload,
                new[] { "Doubled" },
                "Added property 'Doubled' is left out of this reload because one of its accessors was. "
                + "The Failed or Skipped row that names that accessor gives the reason; fix it and rerun.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyCompiledMemberKindChanged,
                new[] { "Score" },
                "Property 'Score' is declared as a field or an event in the compiled assembly. Run 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.AddedPropertyInitializerNotEmittable,
                NoArgs,
                "Added property initializer cannot run in the shim lambda. Run 'uloop compile' to add the property.");
            yield return Case(
                HotReloadWorkerReasonCode.UnsupportedMemberExplicitAccessor,
                NoArgs,
                "Getters, setters, property init accessors, and indexer accessors with no matching accessor on the compiled type, and explicit interface or indexer init accessors, are skipped; "
                + "run 'uloop compile' to apply accessor edits.");
            yield return Case(
                HotReloadWorkerReasonCode.UnsupportedMemberUnsupportedKind,
                NoArgs,
                "Constructors, finalizers, operators, and event accessors are skipped; "
                + "run 'uloop compile' to apply these edits.");
            yield return Case(
                HotReloadWorkerReasonCode.EventCustomAccessor,
                NoArgs,
                "Methods that raise or read an event with custom add/remove accessors are skipped; "
                + "there is no backing field for the shim to reach. Use uloop compile.");
            yield return Case(
                HotReloadWorkerReasonCode.EventNoBackingField,
                NoArgs,
                "Methods that raise or read an abstract, extern, or interface event are skipped; "
                + "there is no backing field for the shim to reach. Use uloop compile.");
            yield return Case(
                HotReloadWorkerReasonCode.EventDelegateTypeNotVisible,
                NoArgs,
                "Methods that raise or read an event whose delegate type is not visible from an external "
                + "assembly are skipped; the shim cannot name the accessor field type. Use uloop compile.");
            yield return Case(
                HotReloadWorkerReasonCode.EventAddedInThisEdit,
                NoArgs,
                "Methods that raise a field-like event added in this edit are skipped; "
                + "the compiled assembly has no backing field yet. Use uloop compile.");
            yield return Case(
                HotReloadWorkerReasonCode.EventSubscriptionToAddedEvent,
                new[] { "Ns.Publisher.Changed" },
                "Subscribes to the event 'Ns.Publisher.Changed', which this edit adds or changes; the compiled "
                + "assembly does not have the event as it is declared now, so the subscription needs 'uloop compile'.");
            yield return Case(
                HotReloadWorkerReasonCode.EventConditionalReceiver,
                NoArgs,
                "Methods that raise or read a field-like event through a conditional receiver "
                + "('a?.E') are skipped; the shim cannot name the conditional receiver as the accessor "
                + "call's argument. Use uloop compile.");
            yield return Case(
                HotReloadWorkerReasonCode.EventPassedByRef,
                NoArgs,
                "Methods that pass a field-like event by ref/out/in are skipped; the shim reads the "
                + "event through an accessor call, which cannot be passed by reference. Use uloop compile.");
            yield return DetailCase(
                HotReloadWorkerReasonCode.EventAccessorRewriteUnavailable,
                NoArgs,
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                "Methods that raise or read a field-like event are skipped when the body cannot be "
                + "rewritten into accessor delegates. Accessor rewrite unavailable: " + GenericMethodFragment);
            yield return Case(
                HotReloadWorkerReasonCode.AccessorContainingTypeNotVisible,
                NoArgs,
                "containing type is not visible from an external assembly (condition c).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorSignatureTypeNotVisible,
                new[] { "global::Example.Hidden" },
                "accessor signature type is not visible from an external assembly: global::Example.Hidden (condition c).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorPropertyIncrementNoShape,
                NoArgs,
                "inaccessible property increment/decrement has no accessor rewrite shape; write it as a "
                + "statement 'X += 1' or 'X = X + 1', which the accessor rewrite handles.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodReturnTypeUnresolved,
                new[] { "Missing" },
                "method return type 'Missing' could not be resolved (missing using directive, typo, or a type that is not compiled yet).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodParameterTypeUnresolved,
                new[] { "Missing" },
                "method parameter type 'Missing' could not be resolved (missing using directive, typo, or a type that is not compiled yet).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodReturnTypeNotVisible,
                NoArgs,
                "method return type is not visible from an external assembly (condition c).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodParameterTypeNotVisible,
                NoArgs,
                "method parameter type is not visible from an external assembly (condition c).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorBodyTypeNotVisible,
                new[] { "global::Example.Hidden" },
                "body uses a type that is not visible from an external assembly: global::Example.Hidden (condition c).");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorIndexerNoShape,
                NoArgs,
                "inaccessible indexer access has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorStructMemberNoShape,
                NoArgs,
                "inaccessible instance member of a struct has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorFieldReferenceAcrossAwaitNoShape,
                new[] { "_point" },
                "inaccessible field '_point' is used by reference (passed as ref, out or in, used as the receiver "
                + "of a call that takes it by reference, or assigned to) in an expression that awaits after "
                + "that use, and its accessor returns a reference that cannot be kept across an await. Await "
                + "into a local first, such as 'int value = await ...;', and use the local in that expression; "
                + "that reads the field after the await, so when the original order matters, read the field "
                + "into a local before the await as well.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorImplicitCallNoShape,
                new[] { "GetEnumerator", "foreach" },
                "inaccessible method 'GetEnumerator' that the compiler calls for foreach has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorEventCompoundAssignmentNoShape,
                NoArgs,
                "compound assignment to an event has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorExtensionMethodGroupNoShape,
                NoArgs,
                "inaccessible extension method used as a method group (not called) has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                NoArgs,
                "inaccessible generic method calls are not rewritten.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMemberKindUnsupported,
                NoArgs,
                "inaccessible member kind is not field/method/property access.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorPropertyNoSetter,
                NoArgs,
                "inaccessible property has no setter to bind.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorPropertyNoGetter,
                NoArgs,
                "inaccessible property has no getter to bind.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorCoalesceAssignmentNoShape,
                NoArgs,
                "null-coalescing assignment writes conditionally and has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorCompoundAssignmentKindUnsupported,
                NoArgs,
                "unsupported compound assignment kind has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorCompoundInaccessibleGetterNoShape,
                NoArgs,
                "compound assignment reading an inaccessible getter with an accessible setter "
                + "has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorDeconstructionPropertyNoShape,
                NoArgs,
                "a deconstruction setting a property with an inaccessible setter has no accessor "
                + "rewrite shape; set that property in its own statement 'X = value;', which the "
                + "accessor rewrite handles.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorAssignmentValueConsumed,
                NoArgs,
                "assignment value is consumed; the setter delegate returns void.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorReceiverDoubleEvaluation,
                NoArgs,
                "receiver with possible side effects would be evaluated twice.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorRefReturningPropertyNoShape,
                NoArgs,
                "inaccessible ref-returning properties have no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorConstructorCallNoShape,
                NoArgs,
                "inaccessible constructor call has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorInitializerAssignmentNoShape,
                NoArgs,
                "inaccessible member set or filled in an object/collection initializer has no "
                + "accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorConditionalAccessNoShape,
                NoArgs,
                "inaccessible member access via conditional access has no rewrite shape. "
                + "Testing the receiver for null first and writing the use without '?' removes this obstacle.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorLocalFunctionTypeParameterNoShape,
                new[] { "T" },
                "inaccessible member used through the type parameter 'T' of a generic local function has no "
                + "accessor rewrite shape. A local function that names the concrete type is rewritten, "
                + "if the member can be used on that type without a cast.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorPropertyPatternNoShape,
                new[] { "Secret", "Inner.Secret" },
                "inaccessible member 'Secret' named in a property pattern has no accessor rewrite shape; "
                + "read 'Inner.Secret' from the matched value with a member access outside the pattern instead "
                + "('value.Inner.Secret').");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorRefReturningMethodNoShape,
                NoArgs,
                "inaccessible methods that return by ref have no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorRefLikeSignatureNoShape,
                NoArgs,
                "inaccessible member that takes or returns a ref struct has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorTooManyParametersNoShape,
                NoArgs,
                "inaccessible member with more than 16 parameters, its instance counted as one, has no accessor rewrite shape.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorRefOutInParameterNotRewritten,
                NoArgs,
                "inaccessible method calls with ref/out/in parameters are not rewritten; the call is "
                + "refused whatever is passed, because the rewrite cannot forward ref/out/in parameters. "
                + "No form of this call applies while the callee stays a compiled inaccessible method - an "
                + "added method that calls it is refused for the same reason. Only a method this same "
                + "reload adds is called directly with ref/out/in arguments, so declare that logic as a "
                + "method this reload adds, or route the work through an API this code can already "
                + "access, to keep the edit applying without leaving Play Mode.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorNamedArgumentNotRewritten,
                NoArgs,
                "inaccessible method calls with named arguments are not rewritten.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorOptionalOrParamsArgumentNotRewritten,
                NoArgs,
                "inaccessible method calls with omitted optional or expanded params arguments "
                + "are not rewritten.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodGroupNoShape,
                new[] { "Helper", " (such as 'a => Helper(a)')" },
                "inaccessible method group 'Helper' (non-invocation) has no accessor rewrite shape. "
                + "A call is rewritten, so wrapping the method group in a lambda that calls it "
                + "(such as 'a => Helper(a)') keeps hot reloading.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodGroupNoShape,
                new[] { "Helper", "" },
                "inaccessible method group 'Helper' (non-invocation) has no accessor rewrite shape. "
                + "A call is rewritten, so wrapping the method group in a lambda that calls it "
                + "keeps hot reloading.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodGroupSubscribeNoShape,
                new[] { "Helper", " (such as 'a => Helper(a)')" },
                "inaccessible method group 'Helper' on the right of '+=' has no accessor rewrite "
                + "shape. If compiled code removes it with '-= Helper', a lambda here would stay "
                + "subscribed after that removal, so run 'uloop compile' instead; otherwise wrapping "
                + "the method group in a lambda that calls it (such as 'a => Helper(a)') keeps hot "
                + "reloading.");
            yield return Case(
                HotReloadWorkerReasonCode.AccessorMethodGroupUnsubscribeNoShape,
                new[] { "Helper" },
                "inaccessible method group 'Helper' on the right of '-=' has no accessor rewrite shape, "
                + "and wrapping it in a lambda would remove a different delegate and leave the handler "
                + "subscribed.");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeSymbolUnresolved,
                new string[0],
                "Could not resolve a declared type symbol.");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeGeneric,
                new[] { "Example.Type" },
                "Generic introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypePartial,
                new[] { "Example.Type" },
                "Partial introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeRecord,
                new[] { "Example.Type" },
                "Record introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeFileLocal,
                new[] { "Example.Type" },
                "File-local introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeRefLike,
                new[] { "Example.Type" },
                "Ref-like introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeUnsafe,
                new[] { "Example.Type" },
                "Unsafe introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeUnityObject,
                new[] { "Example.Type" },
                "Unity object introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeSerializable,
                new[] { "Example.Type" },
                "Serializable introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeModuleInitializer,
                new[] { "Example.Type" },
                "Module initializer introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeUnsupported,
                new[] { "Example.Type" },
                "Unsupported introduced type requires a compile: Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeInternalOverride,
                new[] { "Example.Type", "Read" },
                "Internal override in an introduced type requires a compile: Example.Type.Read");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeConstValueUnverifiable,
                new[] { "Example.Other.Limit", "Example.Type" },
                "Const value cannot be verified: Example.Other.Limit referenced by Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeConstChanged,
                new[] { "Example.Other.Limit", "Example.Type" },
                "Changed const requires a compile: Example.Other.Limit referenced by Example.Type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeAddedMemberOutsideAMethod,
                new[] { "Example.Type", "Example.Other.Length" },
                "Introduced type requires a compile: Example.Type uses the added member 'Example.Other.Length' "
                + "outside the body of an ordinary method or a getter-only property, where a member of the last "
                + "compile would run in its place");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeLoopMethodMadePublic,
                new[] { "Example.Type", "Example.Other.GetEnumerator()" },
                "Introduced type requires a compile: Example.Type has a 'foreach' that would call "
                + "'Example.Other.GetEnumerator()', which Unity's compiler passes over for the interface, since "
                + "it is not public. To keep the type in hot reload, loop over a variable of the interface type");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeDelegate,
                new[] { "Example.Handler" },
                "Delegate introduced type requires a compile: Example.Handler");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeNested,
                new[] { "Example.Outer/Inner" },
                "Nested type requires a compile: Example.Outer/Inner");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeNestedDeclaration,
                new[] { "Example.Outer", "Inner" },
                "Nested declaration inside an introduced type requires a compile: Example.Outer/Inner");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeChanged,
                new[] { "Example.Type" },
                "Changed introduced type requires a compile: Example.Type");
            yield return DetailArgsCase(
                HotReloadWorkerReasonCode.IntroducedTypeChanged,
                new[] { "Example.Type" },
                HotReloadWorkerReasonCode.IntroducedTypeDifferenceList,
                new[] { "header, added:Example.Type::Extra()" },
                "Changed introduced type requires a compile: Example.Type"
                + " Declaration differences: header, added:Example.Type::Extra().");
            yield return DetailArgsCase(
                HotReloadWorkerReasonCode.IntroducedTypeMemberBodyChanged,
                new[] { "Example.Type" },
                HotReloadWorkerReasonCode.IntroducedTypeDifferenceList,
                new[] { "Example.Type::.ctor()" },
                "Changed member body of introduced type requires a compile: Example.Type"
                + " Changed members: Example.Type::.ctor()."
                + " Only ordinary method bodies and getter-only property bodies of an introduced type can be hot reloaded.");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeDifferenceList,
                new[] { "header, order" },
                "header, order");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeArtifactUnusable,
                new[] { "an artifact could not be read." },
                "Introduced types require a compile: an artifact could not be read.");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeInputsUnreadable,
                new string[0],
                "Introduced types require a compile: the target assembly or its references could not be read.");
            yield return Case(
                HotReloadWorkerReasonCode.IntroducedTypeIdentityMismatch,
                new string[0],
                "Introduced types require a compile: the target assembly identity does not match the request.");
            yield return Case(
                HotReloadWorkerReasonCode.EditorIsolatedAddedMethodCaller,
                new[] { "Host.Added()" },
                "Calls the added method 'Host.Added()', which this reload did not apply; the caller was left unpatched. "
                + "That method's own row gives the reason: fix its compile error when it Failed, or the failure "
                + "elsewhere in its file when it was Skipped, and reload again, or run 'uloop compile'.");
        }

        /// <summary>
        /// What: a carried-in skip nested under an added property keeps only its facts, so the
        /// step chosen for the accessor's own row is not repeated here with other wording.
        /// </summary>
        [Test]
        public void Render_AddedPropertyWithCarriedInDetail_KeepsTheDetailToItsFacts()
        {
            string rendered = HotReloadWorkerReasonText.Render(
                AddedPropertyWithDetail(CarriedInDetail(HotReloadWorkerReasonCode.AddedMethodBodyBindsCompiledSignature)));

            Assert.That(
                rendered,
                Does.EndWith(
                    "The property body was refused because: The added member's body could not be fully bound "
                    + "in the hot-reload compilation (CS1503: cannot convert): this reload declares "
                    + "'Example.Payload' from source, while the compiled signatures of 'Example.Registry', "
                    + "declared in 'Assets/Registry.cs', still name the compiled 'Example.Payload', so it is skipped."));
            Assert.That(rendered, Does.Not.Contain("Pass "));
        }

        /// <summary>
        /// What: an added property refused for a carried-in skip ends by pointing to the accessor's
        /// Skipped row instead of asking for a compile, for either carried-in reason.
        /// </summary>
        [Test]
        public void Render_AddedPropertyWithCarriedInDetail_PointsToTheAccessorRow()
        {
            string compiledSignature = HotReloadWorkerReasonText.Render(
                AddedPropertyWithDetail(CarriedInDetail(HotReloadWorkerReasonCode.AddedMethodBodyBindsCompiledSignature)));
            string carriedIn = HotReloadWorkerReasonText.Render(
                AddedPropertyWithDetail(
                    CarriedInDetail(HotReloadWorkerReasonCode.AddedMethodCallsIntroducedMemberBoundToCompiledType)));

            string expectedStart = "Uses an added property that hot reload cannot emit. "
                + "The Skipped row for the property's accessor names the step to take. "
                + "The property body was refused because: ";
            Assert.That(compiledSignature, Does.StartWith(expectedStart));
            Assert.That(carriedIn, Does.StartWith(expectedStart));
            Assert.That(compiledSignature, Does.Not.Contain("uloop compile"));
            Assert.That(carriedIn, Does.Not.Contain("uloop compile"));
        }

        /// <summary>
        /// What: an added property refused for any other reason still ends with the compile call.
        /// </summary>
        [Test]
        public void Render_AddedPropertyWithOtherDetail_KeepsTheCompileCall()
        {
            TransformWorkerReasonDto detail = new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.AddedMethodBodyUnbound,
                args = new[] { "CS0103: missing" }
            };

            string rendered = HotReloadWorkerReasonText.Render(AddedPropertyWithDetail(detail));

            Assert.That(
                rendered,
                Does.StartWith(
                    "Uses an added property that hot reload cannot emit. Run 'uloop compile'. "
                    + "The property body was refused because: "));
            Assert.That(rendered, Does.Not.Contain("accessor names the step"));
        }

        private static TransformWorkerReasonDto AddedPropertyWithDetail(TransformWorkerReasonDto detail)
        {
            return new TransformWorkerReasonDto
            {
                code = HotReloadWorkerReasonCode.AddedPropertyUnavailableAddedProperty,
                args = NoArgs,
                detail = detail
            };
        }

        private static TransformWorkerReasonDto CarriedInDetail(HotReloadWorkerReasonCode code)
        {
            return new TransformWorkerReasonDto
            {
                code = code,
                args = new[] { "CS1503: cannot convert", "'Example.Payload'", "'Example.Registry'", "'Assets/Registry.cs'" }
            };
        }

        private static TestCaseData Case(HotReloadWorkerReasonCode code, string[] args, string expected)
        {
            return new TestCaseData(code.ToString(), args, null, null, expected).SetName("Render_" + code);
        }

        // The detail of a composed reason carries values of its own here, which the no-argument
        // DetailCase cannot express.
        private static TestCaseData DetailArgsCase(
            HotReloadWorkerReasonCode code,
            string[] args,
            HotReloadWorkerReasonCode detailCode,
            string[] detailArgs,
            string expected)
        {
            return new TestCaseData(code.ToString(), args, detailCode.ToString(), detailArgs, expected)
                .SetName("Render_" + code + "_WithDetailArgs");
        }

        private static TestCaseData DetailCase(
            HotReloadWorkerReasonCode code,
            string[] args,
            HotReloadWorkerReasonCode detailCode,
            string expected)
        {
            return new TestCaseData(code.ToString(), args, detailCode.ToString(), NoArgs, expected)
                .SetName("Render_" + code + "_WithDetail");
        }
    }
}
