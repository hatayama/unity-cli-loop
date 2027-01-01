using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    internal static partial class HotReloadWorkerReasonText
    {
        /// <summary>
        /// Adds the reasons an accessor rewrite, an event use, or an unsupported member was rejected.
        /// </summary>
        private static void AddAccessorTemplates(
            Dictionary<HotReloadWorkerReasonCode, ReasonTemplate> templates)
        {
            templates.Add(
                HotReloadWorkerReasonCode.UnsupportedMemberExplicitAccessor,
                Plain(
                    "Getters, setters, property init accessors, and indexer accessors with no matching accessor on the compiled type, and explicit interface or indexer init accessors, are skipped; "
                    + "run 'uloop compile' to apply accessor edits.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.UnsupportedMemberUnsupportedKind,
                Plain(
                    "Constructors, finalizers, operators, and event accessors are skipped; "
                    + "run 'uloop compile' to apply these edits.",
                    0));

            templates.Add(
                HotReloadWorkerReasonCode.EventCustomAccessor,
                Plain(
                    "Methods that raise or read an event with custom add/remove accessors are skipped; "
                    + "there is no backing field for the shim to reach. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventNoBackingField,
                Plain(
                    "Methods that raise or read an abstract, extern, or interface event are skipped; "
                    + "there is no backing field for the shim to reach. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventDelegateTypeNotVisible,
                Plain(
                    "Methods that raise or read an event whose delegate type is not visible from an external "
                    + "assembly are skipped; the shim cannot name the accessor field type. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventAddedInThisEdit,
                Plain(
                    "Methods that raise a field-like event added in this edit are skipped; "
                    + "the compiled assembly has no backing field yet. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventSubscriptionToAddedEvent,
                Plain(
                    "Subscribes to the event '{0}', which this edit adds or changes; the compiled assembly does not "
                    + "have the event as it is declared now, so the subscription needs 'uloop compile'.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.EventNameof,
                Plain(
                    "Methods that name a field-like event inside nameof are skipped; the shim is a different "
                    + "type and cannot keep the bare event name. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventConditionalReceiver,
                Plain(
                    "Methods that raise or read a field-like event through a conditional receiver "
                    + "('a?.E') are skipped; the shim cannot name the conditional receiver as the accessor "
                    + "call's argument. Use uloop compile.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.EventPassedByRef,
                Plain(
                    "Methods that pass a field-like event by ref/out/in are skipped; the shim reads the "
                    + "event through an accessor call, which cannot be passed by reference. Use uloop compile.",
                    0));
            // Why the sentence ends in a colon and the separator is empty: the rejected accessor
            // rewrite is the whole reason the method was skipped, so it reads as one sentence.
            templates.Add(
                HotReloadWorkerReasonCode.EventAccessorRewriteUnavailable,
                RequiringDetail(
                    "Methods that raise or read a field-like event are skipped when the body cannot be "
                    + "rewritten into accessor delegates. Accessor rewrite unavailable: ",
                    0,
                    string.Empty,
                    string.Empty));

            // The accessor fragments below never stand alone: each one is the detail of a skip
            // reason above, and reads as the continuation of that sentence.
            templates.Add(
                HotReloadWorkerReasonCode.AccessorContainingTypeNotVisible,
                Plain("containing type is not visible from an external assembly (condition c).", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorSignatureTypeNotVisible,
                Plain(
                    "accessor signature type is not visible from an external assembly: {0} (condition c).",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorPropertyIncrementNoShape,
                // Why name the rewrite: the accessor rewrite already handles the same write as a
                // plain or compound assignment statement, so that edit applies without a compile.
                Plain(
                    "inaccessible property increment/decrement has no accessor rewrite shape; write it "
                    + "as a statement 'X += 1' or 'X = X + 1', which the accessor rewrite handles.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodReturnTypeUnresolved,
                Plain(
                    "method return type '{0}' could not be resolved (missing using directive, typo, or a type that is not compiled yet).",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodParameterTypeUnresolved,
                Plain(
                    "method parameter type '{0}' could not be resolved (missing using directive, typo, or a type that is not compiled yet).",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodReturnTypeNotVisible,
                Plain("method return type is not visible from an external assembly (condition c).", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodParameterTypeNotVisible,
                Plain("method parameter type is not visible from an external assembly (condition c).", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorBodyTypeNotVisible,
                Plain(
                    "body uses a type that is not visible from an external assembly: {0} (condition c).",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorIndexerNoShape,
                Plain("inaccessible indexer access has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorStructMemberNoShape,
                Plain("inaccessible instance member of a struct has no accessor rewrite shape.", 0));
            // Why its own shape: a field accessor returns a reference, so a use that keeps that reference
            // while a later await in the same expression runs does not compile in the shim (CS8178).
            templates.Add(
                HotReloadWorkerReasonCode.AccessorFieldReferenceAcrossAwaitNoShape,
                Plain(
                    "inaccessible field '{0}' is used by reference (passed as ref, out or in, used as the receiver "
                    + "of a call that takes it by reference, or assigned to) in an expression that awaits after "
                    + "that use, and its accessor returns a reference that cannot be kept across an await. Await "
                    + "into a local first, such as 'int value = await ...;', and use the local in that expression; "
                    + "that reads the field after the await, so when the original order matters, read the field "
                    + "into a local before the await as well.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorImplicitCallNoShape,
                Plain(
                    "inaccessible method '{0}' that the compiler calls for {1} has no accessor rewrite shape.",
                    2));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorEventCompoundAssignmentNoShape,
                Plain("compound assignment to an event has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorExtensionMethodGroupNoShape,
                Plain("inaccessible extension method used as a method group (not called) has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten,
                Plain("inaccessible generic method calls are not rewritten.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMemberKindUnsupported,
                Plain("inaccessible member kind is not field/method/property access.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorPropertyNoSetter,
                Plain("inaccessible property has no setter to bind.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorPropertyNoGetter,
                Plain("inaccessible property has no getter to bind.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorCoalesceAssignmentNoShape,
                Plain(
                    "null-coalescing assignment writes conditionally and has no accessor rewrite shape.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorCompoundAssignmentKindUnsupported,
                Plain("unsupported compound assignment kind has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorCompoundInaccessibleGetterNoShape,
                Plain(
                    "compound assignment reading an inaccessible getter with an accessible setter "
                    + "has no accessor rewrite shape.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorDeconstructionPropertyNoShape,
                // Why name the rewrite: the accessor rewrite already handles the same write as a
                // plain assignment statement, so that edit applies without a compile.
                Plain(
                    "a deconstruction setting a property with an inaccessible setter has no accessor "
                    + "rewrite shape; set that property in its own statement 'X = value;', which the "
                    + "accessor rewrite handles.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorAssignmentValueConsumed,
                Plain("assignment value is consumed; the setter delegate returns void.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorReceiverDoubleEvaluation,
                Plain("receiver with possible side effects would be evaluated twice.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorRefReturningPropertyNoShape,
                Plain("inaccessible ref-returning properties have no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorConstructorCallNoShape,
                Plain("inaccessible constructor call has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorInitializerAssignmentNoShape,
                Plain(
                    "inaccessible member set or filled in an object/collection initializer has no "
                    + "accessor rewrite shape.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorConditionalAccessNoShape,
                // Why name the null check: the accessor rewrite can only handle the plain use. Why not
                // promise that it does: the plain use may have another form that is refused.
                Plain(
                    "inaccessible member access via conditional access has no rewrite shape. "
                    + "Testing the receiver for null first and writing the use without '?' removes this obstacle.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorLocalFunctionTypeParameterNoShape,
                // Why the concrete type: a local function that names it applies without a compile. Why
                // not with a cast: a cast of a struct to the interface is a copy of it.
                Plain(
                    "inaccessible member used through the type parameter '{0}' of a generic local function has no "
                    + "accessor rewrite shape. A local function that names the concrete type is rewritten, "
                    + "if the member can be used on that type without a cast.",
                    1));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorPropertyPatternNoShape,
                // Why the member access: the accessor rewrite reads an inaccessible member through
                // one, so the same test written outside the pattern applies.
                Plain(
                    "inaccessible member '{0}' named in a property pattern has no accessor rewrite shape; "
                    + "read '{1}' from the matched value with a member access outside the pattern instead "
                    + "('value.{1}').",
                    2));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorRefReturningMethodNoShape,
                Plain("inaccessible methods that return by ref have no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorConditionalMethodNotRewritten,
                Plain(
                    "inaccessible [Conditional] method calls are not rewritten, because the compiler omits them "
                    + "when the condition symbol is not defined.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorRefLikeSignatureNoShape,
                Plain("inaccessible member that takes or returns a ref struct has no accessor rewrite shape.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorTooManyParametersNoShape,
                Plain(
                    "inaccessible member with more than 16 parameters, its instance counted as one, has no accessor "
                    + "rewrite shape.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorRefOutInParameterNotRewritten,
                Plain(
                    "inaccessible method calls with ref/out/in parameters are not rewritten; the call is "
                    + "refused whatever is passed, because the rewrite cannot forward ref/out/in parameters. "
                    + "No form of this call applies while the callee stays a compiled inaccessible method - an "
                    + "added method that calls it is refused for the same reason. Only a method this same "
                    + "reload adds is called directly with ref/out/in arguments, so declare that logic as a "
                    + "method this reload adds, or route the work through an API this code can already "
                    + "access, to keep the edit applying without leaving Play Mode.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorNamedArgumentNotRewritten,
                Plain("inaccessible method calls with named arguments are not rewritten.", 0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorOptionalOrParamsArgumentNotRewritten,
                Plain(
                    "inaccessible method calls with omitted optional or expanded params arguments "
                    + "are not rewritten.",
                    0));
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodGroupNoShape,
                Plain(
                    "inaccessible method group '{0}' (non-invocation) has no accessor rewrite shape. "
                    + "A call is rewritten, so wrapping the method group in a lambda that calls "
                    + "it{1} keeps hot reloading.",
                    2));
            // Why the compile comes first: a compiled '-= {0}' elsewhere removes only the method
            // group, so wrapping this handler in a lambda would leave it subscribed for good. This
            // reason is reached only where the whole body is rewritten or the '+=' sits inside a
            // closure, so leaving the line as it is never makes the body apply.
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodGroupSubscribeNoShape,
                Plain(
                    "inaccessible method group '{0}' on the right of '+=' has no accessor rewrite "
                    + "shape. If compiled code removes it with '-= {0}', a lambda here would stay "
                    + "subscribed after that removal, so run 'uloop compile' instead; otherwise wrapping "
                    + "the method group in a lambda that calls it{1} keeps hot reloading.",
                    2));
            // Why no lambda is offered: a lambda on the right of '-=' is a new delegate, so the
            // rewrite would compile and silently leave the original handler subscribed.
            templates.Add(
                HotReloadWorkerReasonCode.AccessorMethodGroupUnsubscribeNoShape,
                Plain(
                    "inaccessible method group '{0}' on the right of '-=' has no accessor rewrite shape, "
                    + "and wrapping it in a lambda would remove a different delegate and leave the handler "
                    + "subscribed.",
                    1));
        }
    }
}
