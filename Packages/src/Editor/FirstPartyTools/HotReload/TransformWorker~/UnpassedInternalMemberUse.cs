using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// A use, inside a method body, of an internal member declared by a compiled type of the target
/// assembly that the run does not declare: the worker's binding reports the member as missing,
/// while the shim compile binds it and the patched method can call it.
/// </summary>
/// <remarks>
/// Why the worker reports such a member as missing rather than inaccessible: its binding
/// compilation imports a referenced assembly through the public surface only, so an internal
/// member of a compiled type is not there at all. The shim compile references a copy of the
/// target assembly with every member made public.
/// </remarks>
internal sealed class UnpassedInternalMemberUse
{
    private const string SimpleNameLookupDiagnosticId = "CS0103";

    private static readonly HashSet<string> MemberNotFoundDiagnosticIds =
        new HashSet<string>(StringComparer.Ordinal) { SimpleNameLookupDiagnosticId, "CS1061", "CS0117" };

    private UnpassedInternalMemberUse(
        INamedTypeSymbol declaringType,
        string memberArgument,
        UnpassedInternalMemberUseForm form,
        bool isOfAPatchableKind,
        bool canBePatchedInPlace,
        bool mayRunOutsideThePatchedMethod,
        bool isSimpleNameLookup)
    {
        Debug.Assert(!string.IsNullOrEmpty(memberArgument), "memberArgument must not be null or empty.");
        DeclaringType = declaringType;
        MemberArgument = memberArgument;
        Form = form;
        IsOfAPatchableKind = isOfAPatchableKind;
        CanBePatchedInPlace = canBePatchedInPlace;
        MayRunOutsideThePatchedMethod = mayRunOutsideThePatchedMethod;
        IsSimpleNameLookup = isSimpleNameLookup;
    }

    /// <summary>The compiled type that declares the member, read with every member visible.</summary>
    internal INamedTypeSymbol DeclaringType { get; }

    /// <summary>
    /// How a reason names what is internal: the quoted name of the member the use names, or the
    /// accessor of a public property or indexer, such as "The setter of 'Length'", when only that
    /// accessor is internal.
    /// </summary>
    internal string MemberArgument { get; }

    /// <summary>Where the use runs and how it is named.</summary>
    internal UnpassedInternalMemberUseForm Form { get; }

    /// <summary>
    /// True when the use is a field, a property or an invoked method, the kinds a partial type
    /// patches in place once they have their receiver.
    /// </summary>
    internal bool IsOfAPatchableKind { get; }

    /// <summary>True when the patched method itself runs the use, so a guard may let the body through.</summary>
    internal bool CanBePatchedInPlace { get; }

    /// <summary>
    /// True when the use runs outside the patched method (in a closure, an async or iterator state
    /// machine, or a delegating shim), or when a closure in the body works with a value the worker
    /// could not resolve, so the worker cannot rule out that the closure reaches the member.
    /// </summary>
    internal bool MayRunOutsideThePatchedMethod { get; }

    /// <summary>
    /// True when the use names the member by its bare name, such as an inherited member named
    /// without 'this.': a failed bare-name lookup (CS0103), or a bare-name use of a property whose
    /// accessor is internal (CS0200, CS0154). Not a member name of an object or with initializer or
    /// a property pattern, which has no receiver either but is looked up on the value being created
    /// or matched.
    /// </summary>
    internal bool IsSimpleNameLookup { get; }

    /// <summary>
    /// The use <paramref name="error"/> reports, or null when the error is not a missing member that
    /// turns out to be an internal member of a compiled type of the target assembly the run does
    /// not declare.
    /// </summary>
    internal static UnpassedInternalMemberUse FindOrNull(
        Diagnostic error,
        SemanticModel semanticModel,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        INamedTypeSymbol enclosingType,
        IAssemblySymbol targetAssembly,
        PatchBindingCompilation patchBindingOrNull)
    {
        Debug.Assert(error != null, "error must not be null.");
        Debug.Assert(semanticModel != null, "semanticModel must not be null.");
        Debug.Assert(bodyNode != null, "bodyNode must not be null.");
        Debug.Assert(decision != null, "decision must not be null.");
        Debug.Assert(enclosingType != null, "enclosingType must not be null.");

        bool isInapplicableCall = InapplicableCallName.IsInapplicableCallDiagnostic(error);
        if (targetAssembly == null || (!isInapplicableCall && !MemberNotFoundDiagnosticIds.Contains(error.Id)))
        {
            return null;
        }

        SimpleNameSyntax name = isInapplicableCall
            ? InapplicableCallName.FindOrNull(error, bodyNode)
            : FindReportedNameOrNull(error, bodyNode);
        if (name == null)
        {
            return null;
        }

        // Why an inapplicable call skips the receiver's own members: such a call is looked up only
        // as an internal extension. Outside the patched method that lookup only refuses the use; in
        // the method's own statements the patch binding decides it, so the call is let through only
        // where the compiler calls that internal extension. Why a same-named
        // instance method of the receiver does not stop the refusal: the compiler goes on to the
        // extension methods when no instance method takes the call, so 'value.Name(1)' beside an
        // instance 'Name(string)' calls the internal extension. The cost is a CS1503 that comes from
        // a source and compiled copy of one type next to such an extension: it is skipped too, with
        // this reason, and keeps its compiled behavior.
        bool hasReceiver = HasReceiver(name);
        ISymbol member = isInapplicableCall
            ? null
            : FindInternalMemberOrNull(name, hasReceiver, enclosingType, semanticModel, targetAssembly);

        // Why the extensions after the receiver's own members: 'value.Name(...)' calls an extension
        // only when the receiver's type has no member of that name, and an internal extension
        // declared in a file the run was not given is missing to the worker in the same way.
        // Why two lookups: outside the patched method such a call throws once called, and a
        // candidate the compiler would not pick only words the reason wrongly, so the lookup by name,
        // which reads neither using directives nor overloads, is enough there. In the method's own
        // statements a match lets a partial type patch the call in place, so there the method is
        // the one the patch binding resolves the call to, which the compiler decides.
        UseRunPlace? runPlaceOrNull = null;
        if (member == null && hasReceiver)
        {
            runPlaceOrNull = FindWhereTheUseMayRun(name, bodyNode, methodDeclarationOrNull, decision, semanticModel);
            member = runPlaceOrNull == UseRunPlace.PatchedMethod
                ? UnpassedInternalExtensionLookup.FindInPlaceCallTargetOrNull(name, semanticModel, patchBindingOrNull, targetAssembly)
                : UnpassedInternalExtensionLookup.FindReducedCallTargetOrNull(
                    FindReceiverOrNull(name),
                    name.Identifier.ValueText,
                    semanticModel,
                    targetAssembly);
        }

        if (member == null)
        {
            return null;
        }

        UseRunPlace runPlace = runPlaceOrNull
            ?? FindWhereTheUseMayRun(name, bodyNode, methodDeclarationOrNull, decision, semanticModel);
        bool mayRunOutsideThePatchedMethod = runPlace != UseRunPlace.PatchedMethod;
        bool isSimpleNameLookup = error.Id == SimpleNameLookupDiagnosticId;

        // Why a bare name is out of reach: the shim is a static method, and it qualifies a bare
        // member name only when the worker binds the name. This member never binds there, so the
        // name would reach the shim compile unqualified and fail the whole file.
        bool isOfAPatchableKind = IsPatchableKind(member, name);
        bool canBePatchedInPlace = hasReceiver
            && isOfAPatchableKind
            && !mayRunOutsideThePatchedMethod;
        return new UnpassedInternalMemberUse(
            member.ContainingType,
            "'" + member.Name + "'",
            ChooseForm(runPlace, isSimpleNameLookup),
            isOfAPatchableKind,
            canBePatchedInPlace,
            mayRunOutsideThePatchedMethod,
            isSimpleNameLookup);
    }

    /// <summary>
    /// The use of <paramref name="method"/>, an internal method of a compiled type of the target
    /// assembly, by a call the compiler generates for <paramref name="construct"/> (an await, a
    /// foreach, a deconstruction, ...). Such a call has a receiver and no name in the source, so
    /// its form is never the bare name.
    /// </summary>
    internal static UnpassedInternalMemberUse ForImplicitCall(
        IMethodSymbol method,
        SyntaxNode construct,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        SemanticModel semanticModel)
    {
        return ForCall(method, construct, isSimpleNameLookup: false, bodyNode, methodDeclarationOrNull, decision, semanticModel);
    }

    /// <summary>
    /// The use of <paramref name="member"/>, an internal member of a compiled type of the target
    /// assembly, at <paramref name="node"/>, where the worker sees another member in its place. Why
    /// only a static one counts as named by its bare name: the shim gets the name with its receiver, and
    /// in place of that a static one gets the class of the member that the worker sees.
    /// </summary>
    internal static UnpassedInternalMemberUse ForHidingMember(
        ISymbol member,
        SyntaxNode node,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        SemanticModel semanticModel)
    {
        // Why no extension method: the compiler calls one on a value, as for 'foreach'.
        bool isSimpleNameLookup = member is { IsStatic: true } and not IMethodSymbol { IsExtensionMethod: true }
            && HiddenMemberPickGuard.ReceiverExpressionOrNull(node) == null;
        return ForCall(member, node, isSimpleNameLookup, bodyNode, methodDeclarationOrNull, decision, semanticModel);
    }

    /// <summary>
    /// The use of <paramref name="accessor"/>, an internal accessor of a public or protected
    /// property or indexer of a compiled type of the target assembly, by <paramref name="access"/>,
    /// which reads or writes that member with its receiver or, when
    /// <paramref name="isSimpleNameLookup"/>, by its bare name.
    /// </summary>
    internal static UnpassedInternalMemberUse ForAccessorCall(
        IMethodSymbol accessor,
        SyntaxNode access,
        bool isSimpleNameLookup,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        SemanticModel semanticModel)
    {
        return ForCall(accessor, access, isSimpleNameLookup, bodyNode, methodDeclarationOrNull, decision, semanticModel);
    }

    // Why one shape for all: a call the compiler generates, an accessor call and a field each run where the
    // node that uses them runs, so only the name the reason prints and whether the call is named by
    // a bare name depend on the call, and an accessor names itself when it alone is internal.
    private static UnpassedInternalMemberUse ForCall(
        ISymbol member,
        SyntaxNode caller,
        bool isSimpleNameLookup,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        SemanticModel semanticModel)
    {
        Debug.Assert(member != null, "member must not be null.");
        UseRunPlace runPlace = FindWhereTheUseMayRun(caller, bodyNode, methodDeclarationOrNull, decision, semanticModel);
        bool mayRunOutsideThePatchedMethod = runPlace != UseRunPlace.PatchedMethod;
        return new UnpassedInternalMemberUse(
            member.ContainingType,
            DescribeMember(member),
            ChooseForm(runPlace, isSimpleNameLookup),
            isOfAPatchableKind: true,
            canBePatchedInPlace: !isSimpleNameLookup && !mayRunOutsideThePatchedMethod,
            mayRunOutsideThePatchedMethod,
            isSimpleNameLookup);
    }

    /// <summary>How a reason names this internal member; see <see cref="MemberArgument"/>.</summary>
    internal static string DescribeMember(ISymbol member)
    {
        return member is IMethodSymbol method
            ? UnpassedInternalAccessorLookup.DescribeInternalAccessorOrNull(method)
                ?? "'" + ImplicitCallTargets.DisplayName(method) + "'"
            : "'" + member.Name + "'";
    }

    // Why this order: in a state machine or a delegating shim, neither moving the use nor
    // qualifying it brings it within reach. Inside a closure, a qualified name still runs outside
    // the patched method, so moving the use out is the change that helps. Qualifying a bare name
    // helps only when nothing else keeps the use out.
    private static UnpassedInternalMemberUseForm ChooseForm(UseRunPlace runPlace, bool isSimpleNameLookup)
    {
        if (runPlace == UseRunPlace.StateMachineOrShim)
        {
            return UnpassedInternalMemberUseForm.OutOfReach;
        }

        if (runPlace == UseRunPlace.Closure)
        {
            return UnpassedInternalMemberUseForm.InsideClosure;
        }

        return isSimpleNameLookup
            ? UnpassedInternalMemberUseForm.BareName
            : UnpassedInternalMemberUseForm.OutOfReach;
    }

    // The internal member of a compiled type the run does not declare that 'name' names: looked up
    // on the receiver's type, or on the enclosing type for a bare name.
    private static ISymbol FindInternalMemberOrNull(
        SimpleNameSyntax name,
        bool hasReceiver,
        INamedTypeSymbol enclosingType,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        INamedTypeSymbol start = hasReceiver ? FindReceiverTypeOrNull(name, semanticModel) : enclosingType;
        return start == null
            ? null
            : FindInternalMemberOfUnpassedTypeOrNull(
                start,
                name.Identifier.ValueText,
                outParameterCount: null,
                semanticModel,
                targetAssembly);
    }

    private static SimpleNameSyntax FindReportedNameOrNull(Diagnostic error, SyntaxNode bodyNode)
    {
        Location location = error.Location;
        if (!location.IsInSource
            || location.SourceTree != bodyNode.SyntaxTree
            || !bodyNode.Span.Contains(location.SourceSpan))
        {
            return null;
        }

        // Why a member binding is unwrapped: for 'value?.Name' the compiler reports the whole
        // '.Name' binding, while for 'value.Name' and a bare name it reports the name itself.
        SyntaxNode reported = bodyNode.FindNode(location.SourceSpan, getInnermostNodeForTie: true);
        if (reported is MemberBindingExpressionSyntax binding)
        {
            return binding.Name;
        }

        return reported as SimpleNameSyntax;
    }

    // 'value.Name', 'Type.Name' and 'this.Name', or 'value?.Name'.
    private static bool HasReceiver(SimpleNameSyntax name)
    {
        if (name.Parent is MemberAccessExpressionSyntax access)
        {
            return access.Name == name;
        }

        return name.Parent is MemberBindingExpressionSyntax binding && binding.Name == name;
    }

    private static ExpressionSyntax FindReceiverOrNull(SimpleNameSyntax name)
    {
        return name.Parent is MemberAccessExpressionSyntax access
            ? access.Expression
            : name.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression;
    }

    private static INamedTypeSymbol FindReceiverTypeOrNull(SimpleNameSyntax name, SemanticModel semanticModel)
    {
        ExpressionSyntax receiver = FindReceiverOrNull(name);
        if (receiver == null)
        {
            return null;
        }

        // Why not a type parameter, pointer, dynamic or Nullable<T> receiver: the member is not
        // looked up on a compiled type of the target assembly through any of them.
        INamedTypeSymbol type = semanticModel.GetTypeInfo(receiver).Type as INamedTypeSymbol;
        if (type == null || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return null;
        }

        return type;
    }

    internal static ISymbol FindInternalMemberOfUnpassedTypeOrNull(
        INamedTypeSymbol start,
        string memberName,
        int? outParameterCount,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        foreach (INamedTypeSymbol type in EnumerateUnpassedCompiledTypes(start, semanticModel, targetAssembly))
        {
            // Why internal only: another type's private member is a use the real compiler rejects
            // too, and protected or protected internal members already bind in the worker.
            foreach (ISymbol member in type.GetMembers(memberName))
            {
                if (member.DeclaredAccessibility == Accessibility.Internal
                    && HasOutParameterCount(member, outParameterCount))
                {
                    return member;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// What: <paramref name="start"/> and its base types as the target assembly declares them, read
    /// with every member visible, leaving out the types of other assemblies and the types the run
    /// declares from source.
    /// </summary>
    internal static IEnumerable<INamedTypeSymbol> EnumerateUnpassedCompiledTypes(
        INamedTypeSymbol start,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        INamedTypeSymbol compiled = FindInTargetAssemblyOrNull(start.OriginalDefinition, semanticModel, targetAssembly);
        for (INamedTypeSymbol type = compiled; type != null; type = type.BaseType?.OriginalDefinition)
        {
            // Why only types of the target assembly: the shim compile makes every member public in
            // the target assembly and in some project assemblies, and the worker cannot tell which
            // others. The full import shows the internal members of another assembly's base type too.
            if (!IsOfAssembly(type, targetAssembly))
            {
                continue;
            }

            // Why skip a type the run declares: its members come from the source parts the run
            // reads, so a member missing there is a part the worker cannot see, which is what the
            // missing-name reason explains. Its compiled copy would still list that member.
            if (IsDeclaredByTheRun(type, semanticModel))
            {
                continue;
            }

            yield return type;
        }
    }

    /// <summary>
    /// What: whether the member is a method whose parameters are exactly the expected number of out
    /// parameters, or no count is expected. A deconstruction calls the Deconstruct with one out
    /// parameter per part and nothing else.
    /// </summary>
    internal static bool HasOutParameterCount(ISymbol member, int? outParameterCount)
    {
        if (outParameterCount == null)
        {
            return true;
        }

        if (member is not IMethodSymbol method)
        {
            return false;
        }

        // Why every part must be out: a Deconstruct with any other parameter is not one a
        // deconstruction can call. An extension's receiver is not a part.
        IEnumerable<IParameterSymbol> parts = method.IsExtensionMethod ? method.Parameters.Skip(1) : method.Parameters;
        return parts.Count() == outParameterCount.Value
            && parts.All(parameter => parameter.RefKind == RefKind.Out);
    }

    // Why names and not symbols: the target assembly comes from a separate compilation that
    // imports every member, so its types are other symbols than the ones this body binds to.
    private static INamedTypeSymbol FindInTargetAssemblyOrNull(
        INamedTypeSymbol type,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        IAssemblySymbol owner = type.ContainingAssembly;
        if (owner == null)
        {
            return null;
        }

        bool declaredByTheRun = owner.Identity.Equals(semanticModel.Compilation.Assembly.Identity);
        if (!declaredByTheRun && !owner.Identity.Equals(targetAssembly.Identity))
        {
            return null;
        }

        return targetAssembly.GetTypeByMetadataName(ConstDriftCollector.ToReflectionMetadataName(type));
    }

    private static bool IsOfAssembly(INamedTypeSymbol type, IAssemblySymbol assembly)
    {
        return type.ContainingAssembly != null && type.ContainingAssembly.Identity.Equals(assembly.Identity);
    }

    // Why the compilation's own assembly: it holds only the types the run declares from source,
    // while Compilation.GetTypeByMetadataName would also find every referenced type.
    internal static bool IsDeclaredByTheRun(INamedTypeSymbol type, SemanticModel semanticModel)
    {
        return semanticModel.Compilation.Assembly.GetTypeByMetadataName(ConstDriftCollector.ToReflectionMetadataName(type)) != null;
    }

    // Why only fields, properties and invoked methods: those are the uses a run has shown to bind
    // in the shim and to work once patched. A method passed as a delegate and an event have not
    // been run that way, so they stay skipped.
    private static bool IsPatchableKind(ISymbol member, SimpleNameSyntax name)
    {
        if (member is IFieldSymbol || member is IPropertySymbol)
        {
            return true;
        }

        return member is IMethodSymbol method && method.MethodKind == MethodKind.Ordinary && IsInvoked(name);
    }

    private static bool IsInvoked(SimpleNameSyntax name)
    {
        SyntaxNode callee = HasReceiver(name) ? name.Parent : name;
        return callee.Parent is InvocationExpressionSyntax invocation && invocation.Expression == callee;
    }

    // Why these places are out of reach: a closure body, an async or iterator state machine, and a
    // delegating shim run as ordinary code of the shim assembly, which the runtime checks for
    // access, so a call to an internal member there throws MethodAccessException after the run
    // reported success. Only the statements copied into the patched method skip that check. Why a
    // state machine or a shim is answered first: it keeps every use in the body out, closure or
    // not, and the scan for a closure over an unresolved value then has nothing left to decide.
    private static UseRunPlace FindWhereTheUseMayRun(
        SyntaxNode name,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        SemanticModel semanticModel)
    {
        if (decision.UsesDelegation || MethodTransformDecider.IsAsyncOrIterator(methodDeclarationOrNull, bodyNode))
        {
            return UseRunPlace.StateMachineOrShim;
        }

        if (IsInsideAClosure(name, bodyNode) || HasAClosureOverAnUnresolvedValue(bodyNode, semanticModel))
        {
            return UseRunPlace.Closure;
        }

        return UseRunPlace.PatchedMethod;
    }

    private static bool IsInsideAClosure(SyntaxNode name, SyntaxNode bodyNode)
    {
        foreach (SyntaxNode closureBody in MethodTransformDecider.FindClosureBodies(bodyNode))
        {
            if (closureBody.Span.Contains(name.Span))
            {
                return true;
            }
        }

        return false;
    }

    // Why a closure over a value the worker could not resolve keeps every use in the body out: the
    // worker reports no error for a use that follows such a value, like the result of an internal
    // member, so it cannot tell whether the closure reaches an internal member through it. A closure
    // runs as ordinary code of the shim assembly, where that use throws once called. The method's
    // own statements run inside the patched method, where a following internal use works, so only
    // closures are checked.
    private static bool HasAClosureOverAnUnresolvedValue(SyntaxNode bodyNode, SemanticModel semanticModel)
    {
        foreach (SyntaxNode closureBody in MethodTransformDecider.FindClosureBodies(bodyNode))
        {
            foreach (SyntaxNode node in closureBody.DescendantNodesAndSelf())
            {
                if (node is ExpressionSyntax expression
                    && semanticModel.GetTypeInfo(expression).Type?.TypeKind == TypeKind.Error)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Where a use may run: in the patched method's own statements, in a state machine or a
    // delegating shim, or in a closure, counting a closure that works with a value the worker could
    // not resolve and so may reach the member through it.
    private enum UseRunPlace
    {
        PatchedMethod,
        StateMachineOrShim,
        Closure
    }
}
