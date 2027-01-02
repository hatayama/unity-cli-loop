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
    /// would use another member of that name without an error, or null. A name in 'nameof' uses none, and
    /// neither does a call that the compiler leaves out.
    /// </summary>
    internal ISymbol FindReplacedWithoutAnErrorOrNull(IReadOnlyList<SyntaxNode> code, SemanticModel semanticModel)
    {
        ConditionalCalls conditionalCalls = new ConditionalCalls(semanticModel, patchBinding);
        SyntaxNode[] nodes = code.SelectMany(conditionalCalls.FindNodesThatRun)
            .Where(node => !NameofRules.IsInsideNameofArgument(node))
            .ToArray();
        return nodes.SelectMany(node => ImplicitCallTargets.FindCalledMethods(semanticModel, node)
                .Select(method => method.AssociatedSymbol ?? method)
                .Append(node is SimpleNameSyntax ? semanticModel.GetSymbolInfo(node).Symbol : null)
                .Where(symbol => symbol != null && ClassifySymbol(symbol) != AddedMemberUse.None)
                .Select(ToDefinition)
                .Where(added => MayStandBesideAnother(added, semanticModel, node.SpanStart)))
            .FirstOrDefault()
            ?? FindUseOnACompiledCopyOrNull(nodes, semanticModel);
    }

    private ISymbol FindUseOnACompiledCopyOrNull(SyntaxNode[] nodes, SemanticModel semanticModel)
    {
        return new CompiledCopyUses(semanticModel, home.AssemblySymbol, nodes).FindAddedInPlaceOfAnotherOrNull();
    }

    // Why always for an extension method: the other one can stand in any class. Why one of those counts
    // for any member as well: it is called where the class has none of the name.
    private bool MayStandBesideAnother(ISymbol added, SemanticModel semanticModel, int position)
    {
        INamedTypeSymbol existingType = FindExistingTypeOrNull(added.ContainingType);
        if (added is IMethodSymbol { IsExtensionMethod: true }
            || (FindReferencedFormOrNull(existingType) is INamedTypeSymbol referenced
                && semanticModel.LookupSymbols(position, referenced, added.Name, includeReducedExtensionMethods: true)
                    .Any(other => other is IMethodSymbol { MethodKind: MethodKind.ReducedExtension })))
        {
            return true;
        }

        for (INamedTypeSymbol type = existingType; type != null; type = type.BaseType)
        {
            if (!type.GetMembers(added.Name).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    // Why not the existing type as it is: it can come from a compilation of its own, and an extension
    // method takes no value of such a type.
    private INamedTypeSymbol FindReferencedFormOrNull(INamedTypeSymbol existingType)
    {
        return compilation.SourceModule.ReferencedAssemblySymbols
            .Where(assembly => assembly.Identity.Equals(existingType.ContainingAssembly.Identity))
            .Select(assembly => assembly.GetTypeByMetadataName(ConstDriftCollector.ToReflectionMetadataName(existingType)))
            .FirstOrDefault(type => type != null);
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
