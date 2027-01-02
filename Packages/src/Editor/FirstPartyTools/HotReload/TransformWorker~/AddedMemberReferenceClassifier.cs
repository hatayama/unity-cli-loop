using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// What a body names that a hot reload added to a type that already exists.
internal enum AddedMemberUse
{
    None,
    MethodsFieldsOrProperties,
    Event
}

// Tells whether a body names a member that the sources of this run add to a type that already
// exists - compiled, or served by an artifact an earlier reload retained - and that the existing
// type does not hold. The name binds in the planning compilation, which sees the adding source,
// but not in an artifact, which compiles against the existing type alone.
internal sealed class AddedMemberReferenceClassifier
{
    private readonly CSharpCompilation compilation;
    private readonly WorkerTypeHome home;
    private readonly IntroducedTypeArtifactMap artifactMap;
    private readonly string targetAssemblyMvid;
    private readonly PatchBindingCompilation patchBinding;

    internal AddedMemberReferenceClassifier(
        CSharpCompilation compilation,
        WorkerTypeHome home,
        IntroducedTypeArtifactMap artifactMap,
        string targetAssemblyMvid)
    {
        this.compilation = compilation;
        this.home = home;
        this.artifactMap = artifactMap;
        this.targetAssemblyMvid = targetAssemblyMvid;
        patchBinding = new PatchBindingCompilation(compilation, home.AssemblySymbol);
    }

    /// <summary>
    /// Event when the bodies use an added event the store cannot keep, otherwise whether they use an
    /// added method, field, property, or store-kept event, also one that the binding does not see on a
    /// value from a file outside the reload. Such an event wins because a body that
    /// uses one is never transformed, so it has to keep failing the way it fails without a stub.
    /// </summary>
    internal AddedMemberUse Classify(IReadOnlyList<SyntaxNode> bodyNodes, SemanticModel semanticModel)
    {
        SyntaxNode[] nodes = bodyNodes.SelectMany(body => body.DescendantNodesAndSelf()).ToArray();
        AddedMemberUse use = Strongest(nodes
            .Select(node => Strongest(new[] { ClassifyNameAt(semanticModel, node), ClassifyCallsOfTheCompiler(semanticModel, node) })));
        return use == AddedMemberUse.None && FindUseOnACompiledCopyOrNull(nodes, semanticModel) != null
            ? AddedMemberUse.MethodsFieldsOrProperties
            : use;
    }

    /// <summary>
    /// The first member of an existing type that the code uses and the edit adds, where the artifact
    /// would use another member of that name without an error, or null. The member that a 'nameof' names is
    /// not used.
    /// </summary>
    // Why a use in a call that the compiler leaves out counts as well: whether the call is left out can
    // depend on the added member, which the artifact does not see.
    internal ISymbol FindReplacedWithoutAnErrorOrNull(IReadOnlyList<SyntaxNode> code, SemanticModel semanticModel)
    {
        SyntaxNode[] nodes = code.SelectMany(part => part.DescendantNodesAndSelf())
            .Where(node => !IsNamedByNameof(node))
            .ToArray();
        return nodes.SelectMany(node => FindReplacedAt(node, semanticModel)).FirstOrDefault()
            ?? FindUseOnACompiledCopyOrNull(nodes, semanticModel);
    }

    private IEnumerable<ISymbol> FindReplacedAt(SyntaxNode node, SemanticModel semanticModel)
    {
        ISymbol named = node is SimpleNameSyntax ? semanticModel.GetSymbolInfo(node).Symbol : null;
        return ImplicitCallTargets.FindCalledMethods(semanticModel, node)
            .Select(method => method.AssociatedSymbol ?? method)
            .Append(named)
            .Where(symbol => symbol != null
                && ClassifySymbol(symbol) != AddedMemberUse.None
                && (IsCalledOnItsValue(symbol, named)
                    || MayStandBesideAnother(ToDefinition(symbol))
                    || IsExtensionMethodInItsPlace(node, symbol)))
            .Select(ToDefinition);
    }

    /// <summary>
    /// The method that a loop in the code would use in the artifact, although Unity's compiler passes over it
    /// for the interface, or null.
    /// </summary>
    // Why only one for the whole assembly: the copy that the artifact is compiled against makes those public
    // and leaves the others as they are. Why both bindings: what the loop walks through can come from a
    // method for the whole assembly, which one does not see, or beside a private one, which the other takes.
    // Why also in a call that the compiler leaves out: that can depend on a type of which the artifact sees
    // another form.
    internal IMethodSymbol FindLoopMethodMadePublicOrNull(SyntaxNode code, SemanticModel semanticModel)
    {
        SemanticModel[] models = { patchBinding.ModelFor(code.SyntaxTree), semanticModel };
        return code.DescendantNodes()
            .SelectMany(node => models.Select(model => LoopMethodMadePublic.FindOrNull(
                model,
                node,
                home.AssemblySymbol,
                accessibility => accessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)))
            .FirstOrDefault(method => method != null);
    }

    // Why not what stands in front of the name: the artifact has to find a member on that.
    private static bool IsNamedByNameof(SyntaxNode node)
    {
        return AssignmentTargetRules.AccessedExpression(node).Parent
                is ArgumentSyntax { Parent: { Parent: InvocationExpressionSyntax invocation } }
            && NameofRules.IsNameofInvocation(invocation);
    }

    // Why an added extension method always counts then: the other one can stand in any class.
    private static bool IsCalledOnItsValue(ISymbol added, ISymbol namedOrNull)
    {
        return added is IMethodSymbol { IsExtensionMethod: true }
            && namedOrNull is not IMethodSymbol { MethodKind: MethodKind.Ordinary };
    }

    // Whether an extension method of the name takes the value, which is called where the class has no
    // member of it. Why in the binding of the patch: the artifact is compiled like one, with the methods
    // that only their own assembly may use. Why beside the edited type the one that runs: an extension method
    // of the last compile takes no value of the edited one, while one of an added class does.
    private bool IsExtensionMethodInItsPlace(SyntaxNode node, ISymbol added)
    {
        SemanticModel patchModel = patchBinding.ModelFor(node.SyntaxTree);
        return TypesWorkedOnAt(node, patchModel)
            .SelectMany(type => new[] { type, FindReferencedFormOrNull(type, patchModel.Compilation) })
            .Where(type => type != null)
            .SelectMany(type => patchModel.LookupSymbols(node.SpanStart, type, added.Name, includeReducedExtensionMethods: true))
            .Any(other => other is IMethodSymbol { MethodKind: MethodKind.ReducedExtension });
    }

    private static IEnumerable<ITypeSymbol> TypesWorkedOnAt(SyntaxNode node, SemanticModel patchModel)
    {
        return HiddenMemberPickGuard.FindReceiverTypeOrNull(patchModel, node) is ITypeSymbol type
            ? new[] { type }
            : ImplicitCallTargets.FindCalledMethods(patchModel, node)
                .SelectMany(called => UnnamedReceiver.FindTypesForCall(patchModel, node, called));
    }

    private static ITypeSymbol FindReferencedFormOrNull(ITypeSymbol type, Compilation binding)
    {
        return type is not INamedTypeSymbol { DeclaringSyntaxReferences: { IsEmpty: false } } edited
            ? null
            : binding.SourceModule.ReferencedAssemblySymbols
                .Select(assembly => assembly.GetTypeByMetadataName(ConstDriftCollector.ToReflectionMetadataName(edited)))
                .FirstOrDefault(found => found != null);
    }

    private ISymbol FindUseOnACompiledCopyOrNull(SyntaxNode[] nodes, SemanticModel semanticModel)
    {
        return new CompiledCopyUses(semanticModel, home.AssemblySymbol, nodes).FindAddedInPlaceOfAnotherOrNull();
    }

    private bool MayStandBesideAnother(ISymbol added)
    {
        for (INamedTypeSymbol type = FindExistingTypeOrNull(added.ContainingType); type != null; type = type.BaseType)
        {
            if (!type.GetMembers(added.Name).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    private INamedTypeSymbol FindExistingTypeOrNull(INamedTypeSymbol type)
    {
        return PlannedAddedMemberNames.FindExistingType(
            type,
            home,
            compilation,
            artifactMap,
            home.AssemblyName,
            targetAssemblyMvid);
    }

    private AddedMemberUse ClassifyNameAt(SemanticModel semanticModel, SyntaxNode node)
    {
        return node is SimpleNameSyntax name ? ClassifyName(semanticModel.GetSymbolInfo(name)) : AddedMemberUse.None;
    }

    // Why beside the names: for syntax such as a deconstruction the source names no method, and the
    // artifact would compile without an error against a member that the added one hides.
    private AddedMemberUse ClassifyCallsOfTheCompiler(SemanticModel semanticModel, SyntaxNode node)
    {
        return Strongest(ImplicitCallTargets.FindCalledMethods(semanticModel, node)
            .Select(method => ClassifySymbol(method.AssociatedSymbol ?? method)));
    }

    private static AddedMemberUse Strongest(IEnumerable<AddedMemberUse> uses)
    {
        AddedMemberUse strongest = AddedMemberUse.None;
        foreach (AddedMemberUse use in uses)
        {
            if (use == AddedMemberUse.Event)
            {
                return use;
            }

            strongest = use == AddedMemberUse.None ? strongest : use;
        }

        return strongest;
    }

    // Overload resolution that fails still reports its candidates, and a body naming an added
    // overload whose arguments do not fit yet should read the same as one that binds.
    private AddedMemberUse ClassifyName(SymbolInfo symbolInfo)
    {
        return symbolInfo.Symbol != null
            ? ClassifySymbol(symbolInfo.Symbol)
            : Strongest(symbolInfo.CandidateSymbols.Select(ClassifySymbol));
    }

    private AddedMemberUse ClassifySymbol(ISymbol symbol)
    {
        ISymbol definition = ToDefinition(symbol);
        INamedTypeSymbol containingType = definition.ContainingType;
        // Why an enum is left out: hot reload never adds an enum member, so a body naming one has
        // to keep failing with the hint that says so rather than being stubbed and patched.
        if (containingType == null
            || containingType.TypeKind == TypeKind.Enum
            || !SymbolEqualityComparer.Default.Equals(containingType.ContainingAssembly, compilation.Assembly))
        {
            return AddedMemberUse.None;
        }

        INamedTypeSymbol existingType = FindExistingTypeOrNull(containingType);
        if (existingType == null)
        {
            return AddedMemberUse.None;
        }

        return ClassifyAgainstExistingType(definition, existingType);
    }

    private static AddedMemberUse ClassifyAgainstExistingType(ISymbol definition, INamedTypeSymbol existingType)
    {
        switch (definition)
        {
            case IMethodSymbol method when method.MethodKind == MethodKind.Ordinary:
                return CompiledMemberMatcher.MatchCompiledOrdinaryMethod(existingType, method) == CompiledMethodMatch.Matched
                    ? AddedMemberUse.None
                    : AddedMemberUse.MethodsFieldsOrProperties;
            case IFieldSymbol field when !field.IsImplicitlyDeclared:
                return CompiledMemberMatcher.MatchCompiledField(existingType, field) == CompiledFieldMatch.Matched
                    ? AddedMemberUse.None
                    : AddedMemberUse.MethodsFieldsOrProperties;
            case IPropertySymbol property when !property.IsIndexer:
                return HoldsMemberOfKind(existingType, property.Name, SymbolKind.Property)
                    ? AddedMemberUse.None
                    : AddedMemberUse.MethodsFieldsOrProperties;
            case IEventSymbol addedEvent:
                if (HoldsMemberOfKind(existingType, addedEvent.Name, SymbolKind.Event))
                {
                    return AddedMemberUse.None;
                }

                // An event the store keeps is patched like an added field, so the body is
                // stubbed as one; any other added event keeps failing the way it does unstubbed.
                return AddedEventStorePolicy.IsStoreBacked(addedEvent, existingType)
                    ? AddedMemberUse.MethodsFieldsOrProperties
                    : AddedMemberUse.Event;
            default:
                return AddedMemberUse.None;
        }
    }

    // A reduced extension method names the static method it was declared as, and a member of a
    // constructed generic type names the member of the generic definition; the existing type is
    // looked up and matched in those terms.
    private static ISymbol ToDefinition(ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
        {
            IMethodSymbol declared = method.ReducedFrom ?? method;
            return declared.OriginalDefinition;
        }

        return symbol.OriginalDefinition;
    }

    private static bool HoldsMemberOfKind(INamedTypeSymbol existingType, string name, SymbolKind kind)
    {
        foreach (ISymbol member in existingType.GetMembers(name))
        {
            if (member.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }
}
