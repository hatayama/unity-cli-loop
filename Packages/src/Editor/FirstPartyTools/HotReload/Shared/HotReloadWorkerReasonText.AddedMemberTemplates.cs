using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    internal static partial class HotReloadWorkerReasonText
    {
        /// <summary>
        /// Adds the reasons an added method, field, or property could not be emitted.
        /// </summary>
        private static void AddAddedMemberTemplates(
            Dictionary<HotReloadWorkerReasonCode, ReasonTemplate> templates)
        {
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodVirtualOrAbstract,
                Plain(
                    "Added virtual, override, or abstract methods are skipped; the loaded type has no vtable slot.",
                    0).EndingWith(CompileCallToActionToAddTheMethod));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodGeneric,
                Plain(
                    "Added generic methods are skipped; hot reload cannot emit a typed shim for them.",
                    0).EndingWith(CompileCallToAction));
            // Why no compile call to action is appended: the sentence already ends with the compile
            // as the step after passing the file that declares the type.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodSignatureTypeUnresolved,
                Plain(
                    "The method signature names a type the hot-reload compilation could not resolve "
                    + "('{0}'), so hot reload cannot tell whether this method already exists in the "
                    + "compiled assembly. If the type is declared in another file of this edit, pass "
                    + "that file with --files too; otherwise run 'uloop compile'.",
                    1));
            // Why each method-group reason names a step before the compile: a call to an added
            // method is rewritten, so a lambda applies without leaving Play Mode, and the compile
            // the reason used to name alone sent readers out of Play Mode for an edit that applies.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupReference,
                Plain(
                    "Methods that capture the added method '{0}' as a method group or delegate are "
                    + "skipped; the shim signature does not match. A call is rewritten, so wrapping the "
                    + "method group in a lambda that calls it{1} keeps hot reloading; otherwise run "
                    + "'uloop compile'.",
                    2));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupSubscription,
                Plain(
                    "Subscribing the added method '{0}' as a method group is skipped; the shim "
                    + "signature does not match. Subscribe a lambda that calls it instead{1}; to remove "
                    + "it later, keep that lambda in an added field and use '-=' with the same field. "
                    + "Otherwise run 'uloop compile'.",
                    2));
            // Why no lambda is offered: a lambda on the right of '-=' is a new delegate, so it would
            // compile and leave the handler subscribed.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodMethodGroupUnsubscription,
                Plain(
                    "Removing the added method '{0}' as a method group with '-=' is skipped; the shim "
                    + "signature does not match, and a lambda there would remove a different delegate. "
                    + "Subscribe through a delegate kept in an added field and '-=' that same field, or "
                    + "run 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodConditionalAccess,
                Plain(
                    "Added-method calls through conditional access are skipped; there is no rewrite shape.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMemberCalledByTheCompiler,
                Plain(
                    "Uses the added member '{0}' through syntax that leaves the call to the compiler, such "
                    + "as 'foreach' or a deconstruction; hot reload redirects only calls that the source "
                    + "names. Call it by name in a method body, or run 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMemberOnAValueOfTheLastCompile,
                Plain(
                    "Uses the added member '{0}' with a value from code that this reload was not given, where a "
                    + "member of the last compile would run in its place. Assign the value to a variable "
                    + "declared with the edited class, not with 'var', and use that variable, calling a method "
                    + "by its name, or run 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall,
                // Why point at the callee's row instead of a compile: the callee was skipped in
                // this same response, and its row names a fix that often needs no compile (such as
                // passing a new file to --files). Repeating a bare compile here hid that fix.
                Plain(
                    "Calls the added method '{0}', which this reload skipped; the Skipped row for that "
                    + "member names the fix. Apply it and rerun; run 'uloop compile' only if that row "
                    + "asks for it.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodTypeNotIntroduced,
                Plain(
                    "Declared on a type that is not in the compiled assembly and was not introduced by this "
                    + "run. Run 'uloop compile'; when the file's introduced-type diagnostics name this type, "
                    + "that line gives the reason it was not introduced.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodInterfaceMember,
                Plain("Interface members are not patchable.", 0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodInaccessibleAccessNoRewrite,
                RequiringDetail(
                    "Added methods whose bodies access private/internal members are skipped when the access "
                    + "has no accessor rewrite (the added method JIT-compiles normally and fails accessibility "
                    + "checks).",
                    0,
                    AccessorRewriteUnavailableSeparator,
                    // Why "to keep the code as written": several fragments end with a no-compile
                    // rewrite, and a bare compile call after it reads as the row asking for a compile.
                    " " + CompileCallToActionToKeepTheCode));
            // Why compile is the only step named: the accessor hint of the plain skip would turn
            // the method into an added one, which the engine still never calls for these messages.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodNotForwardedUnityMessageNeedsCompile,
                Plain(
                    "The added '{0}' is a Unity message that hot reload does not forward (Awake, OnEnable, "
                    + "OnDisable, OnDestroy, and the editor-only messages), so no rewrite of its body would "
                    + "make the engine call it. Run 'uloop compile' to have Unity invoke it.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodBodyUnbound,
                Plain(
                    "The added member's body could not be fully bound in the hot-reload compilation ({0}); "
                    + "hot reload cannot verify a member it cannot bind, so it is skipped. If the name is "
                    + "declared in a new file, pass that file to --files too (new files are not selected "
                    + "automatically). If the name is generated at compile time, for example by a source "
                    + "generator, hot reload cannot see it: run 'uloop compile'. Also run 'uloop compile' if "
                    + "it still does not bind.",
                    1));
            // Why the next step is not worded here: which step works (pass the file, leave it
            // out, undo the edit and leave it out, or compile) depends on how the file entered the
            // run and what the run recorded for it, which only the Editor knows once the run is
            // written. HotReloadSkippedNextStepResolver appends it there.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodBodyBindsCompiledSignature,
                Plain(
                    "The added member's body could not be fully bound in the hot-reload compilation ({0}): "
                    + "this reload declares {1} from source, while the compiled signatures of {2}, declared in "
                    + "{3}, still name the compiled {1}, so it is skipped.",
                    4));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodCallsIntroducedMemberBoundToCompiledType,
                Plain(
                    "The added member's body could not be fully bound in the hot-reload compilation ({0}): "
                    + "the members of the introduced type {1} were bound to the compiled {2} when that type "
                    + "was introduced, while this reload builds {2} from source ({3}), so the {2} this body "
                    + "uses no longer matches and it is skipped.",
                    4));
            // Why a compile is the only step: the use is valid C#, and only a compile moves the type
            // into the assembly, where every reload binds its members the same way.
            templates.Add(
                HotReloadWorkerReasonCode.AddedMethodUsesIntroducedTypeNonPublicMember,
                Plain(
                    "Added members of other types cannot use '{0}', a non-public member of a type hot "
                    + "reload introduced: only the reloads that edit that type can bind it, so the member "
                    + "would be applied on some reloads and dropped on others.",
                    1).EndingWith(CompileCallToAction));

            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldStructHost,
                Plain(
                    "Added fields on struct types are skipped; the store requires a reference-type instance.",
                    0).EndingWith(CompileCallToActionToAddTheField));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldInitializerNotLiteralOrExternalStatic,
                Plain(
                    "Added field '{0}' has an initializer that is not a literal, an externally visible static member, "
                    + "or a public constructor of an externally visible compiled type (instance, host-type, or same-file "
                    + "added members, object initializers, a collection "
                    + "initializer on a type of the edited assembly, a member or type that this edit makes visible to "
                    + "other assemblies, a nested type that this edit adds, and a type of the edited assembly with a non-public "
                    + "constructor when this reload was not given its file cannot run in the shim lambda). Drop the initializer and assign the field inside the patched method "
                    + "instead - an added field without an initializer applies without compiling and starts "
                    + "at default(T); for a reference type, guard the assignment with "
                    + "'if (_field == null) { _field = ...; }' ('??=' is not rewritable). "
                    + "Or run 'uloop compile', which an added nested type needs in any case.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedMemberInitializerLeavesCallerNameOut,
                Plain(
                    "The initializer of '{0}' leaves out the argument of a [CallerMemberName] parameter. Hot reload "
                    + "runs the initializer in whichever member reads '{0}' first, so the compiler would fill in the "
                    + "name of that one. Write the name out as an argument, or run 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeNotExternallyVisible,
                Plain("Added field type is not visible to the shim assembly.", 0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeUnresolved,
                Plain(
                    "Added field type '{0}' could not be resolved; check for a missing using directive or a typo, fix the declaration, and rerun. If the type is declared in a new file, pass that file to --files too (new files are not selected automatically); run 'uloop compile' only if it still does not resolve.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldIncrementNotNumeric,
                Plain(
                    "Increment or decrement of an added field is skipped unless the type is a numeric "
                    + "primitive or enum.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldRefOutIn,
                Plain("Added fields cannot be passed by ref, out, or in.", 0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldConditionalAccess,
                // Why name the null check: the store rewrite handles the plain read, so that edit
                // applies without a compile.
                Plain(
                    "Conditional access to an added field ('a?.F') is skipped; the store read needs the instance. "
                    + "Test 'a' for null and read 'a.F' instead, which the store rewrite handles.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldConsumedWrite,
                Plain(
                    "The value of an assignment to an added field is consumed; the store write returns void.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldDoubleEvalReceiver,
                Plain(
                    "Assignment to an added field or event would evaluate a receiver with possible side effects twice.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldDeconstructionTarget,
                // Why name the plain statement: the store rewrite already handles it, so that edit
                // applies without a compile.
                Plain(
                    "Deconstruction assignment to an added field is skipped; the store write cannot stand as a "
                    + "deconstruction target. Assign the field in its own statement 'F = value;', which the "
                    + "store rewrite handles.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldPropertyPattern,
                // Why name the member access: the store rewrite reads an added field through one, so
                // the same test written outside the pattern applies without a compile.
                Plain(
                    "Property patterns that match an added field are skipped; a pattern member name cannot be "
                    + "replaced by a read of the field's store. Read '{0}' from the matched value with a member "
                    + "access outside the pattern instead ('value.{0}'), which the store rewrite handles.",
                    1).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldValueTypeMemberWrite,
                Plain(
                    "Writes to members of an added value-type field, and instance method calls on that field, "
                    + "cannot be rewritten. Copy the field into a local, change the local, and assign the "
                    + "whole value back.",
                    0).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldUnavailableAddedField,
                Plain("Uses added field '{0}' in a way hot reload cannot emit.", 1).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldCoalesceAssignment,
                Plain(
                    "'??=' on added field '{0}' cannot be rewritten. "
                    + "Write 'if ({0} == null) { {0} = ...; }' instead, or run 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeChanged,
                Plain(
                    "Field '{0}' has a different type in the compiled assembly.",
                    1).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldFieldModifiersChanged,
                Plain(
                    "Field '{0}' changed its static or const modifier in the compiled assembly.",
                    1).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedFieldMemberKindChanged,
                Plain(
                    "Field '{0}' is declared as a property or an event in the compiled assembly.",
                    1).EndingWith(CompileCallToAction));

            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertySetOnly,
                Plain(
                    "Added properties with only a setter are skipped; the shim requires a getter identity.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyVirtualOrAbstract,
                Plain(
                    "Added virtual, override, abstract, or interface properties are skipped; the loaded type has no vtable slot.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyExplicitInterface,
                Plain(
                    "Added explicit interface properties are skipped; the compiled type has no interface member slot.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyInitAccessor,
                Plain(
                    "Added properties with init accessors are skipped; the shim cannot preserve initialization-only assignment.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyPropertyPattern,
                Plain(
                    "Property patterns that match an added property are skipped; a pattern member name cannot "
                    + "be replaced by an accessor shim call.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyGenericHostType,
                Plain(
                    "Added properties on generic types are skipped; one accessor identity and one store entry "
                    + "cannot stand for every closed instantiation.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyStructHost,
                Plain(
                    "Added properties on struct types are skipped; the shim requires a reference-type instance.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyValueTypeUnresolved,
                Plain(
                    "Added property type '{0}' could not be resolved; check for a missing using directive or a typo, "
                    + "fix the declaration, and rerun. If the type is declared in a new file, pass that file to --files too (new files are not selected automatically); run 'uloop compile' only if it still does not resolve.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyValueTypeNotExternallyVisible,
                Plain(
                    "Added property type is not visible to the shim assembly.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyCompoundAssignment,
                Plain(
                    "Compound assignment, increment, and decrement of an added property are skipped; the accessor shim cannot preserve the operation. "
                    + "Rewrite it as a plain assignment statement ('X = X + 1;') to keep hot reloading.",
                    0).EndingWith(CompileCallToActionToKeepTheCode));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyConsumedWrite,
                Plain(
                    "The value of an assignment to an added property is consumed; the setter shim returns void.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyNameofReference,
                Plain(
                    "References to added properties inside nameof are skipped; the member does not exist in the compiled assembly.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyObjectInitializer,
                Plain(
                    "Object initializers that assign added properties are skipped; the setter shim cannot rewrite the initializer.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyDeconstructionTarget,
                Plain(
                    "Deconstruction assignment to an added property is skipped; the setter shim cannot stand as a "
                    + "deconstruction target.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyConditionalAccess,
                Plain(
                    "Conditional access to added properties is skipped; there is no rewrite shape.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyRefOutIn,
                Plain(
                    "Added properties cannot be passed by ref, out, or in.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyUnavailableAddedProperty,
                Composing(
                    "Uses an added property that hot reload cannot emit.",
                    0,
                    " The property body was refused because: ",
                    "").EndingWith(CompileCallToAction).EndingWithWhenDetailIsCarriedIn(AccessorRowNamesTheStep));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyAccessorExcludedFromReload,
                // Why no single row is named: an accessor is left out when its own shim failed to
                // compile, when it calls one that did, or when its file was dropped, and the
                // worker cannot tell those apart. Each of them reports the accessor on its own row.
                Plain(
                    "Added property '{0}' is left out of this reload because one of its accessors was. "
                    + "The Failed or Skipped row that names that accessor gives the reason; fix it and "
                    + "rerun.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyCompiledMemberKindChanged,
                Plain(
                    "Property '{0}' is declared as a field or an event in the compiled assembly.",
                    1).EndingWith(CompileCallToAction));
            templates.Add(
                HotReloadWorkerReasonCode.AddedPropertyInitializerNotEmittable,
                Plain(
                    "Added property initializer cannot run in the shim lambda.",
                    0).EndingWith(CompileCallToActionToAddTheProperty));
        }
    }
}
