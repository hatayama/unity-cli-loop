using System;
using Microsoft.CodeAnalysis;

// Tells whether an event a body subscribes to is one this edit adds. A subscription the added-field
// store does not take ends in the event's add or remove accessor, written as it is or called through
// an accessor delegate, and both come from the assembly that serves the event's declaring type. An
// event that assembly lacks would fail the shim compile or the bind instead of skipping the method.
internal sealed class AddedEventLookup
{
    private readonly WorkerTypeHome _home;
    private readonly WorkerSourceUnit _sourceUnit;
    private readonly SemanticModel _semanticModel;

    internal AddedEventLookup(WorkerTypeHome home, WorkerSourceUnit sourceUnit, SemanticModel semanticModel)
    {
        _home = home ?? throw new ArgumentNullException(nameof(home));
        _sourceUnit = sourceUnit ?? throw new ArgumentNullException(nameof(sourceUnit));
        _semanticModel = semanticModel ?? throw new ArgumentNullException(nameof(semanticModel));
    }

    /// <summary>
    /// Whether the compiled declaring type lacks the event as the edit declares it: it has none of
    /// that name, or the edit made it (non-)static or changed its type.
    /// </summary>
    internal bool LacksCompiledEvent(IEventSymbol eventSymbol)
    {
        // An event read from metadata belongs to an assembly the edit does not compile, so it is
        // there already.
        if (eventSymbol.DeclaringSyntaxReferences.IsEmpty)
        {
            return false;
        }

        // Why the definition: the compiled type is one as well, so the event of a Host<int> has to be
        // compared as the event of Host<T>.
        IEventSymbol edited = eventSymbol.OriginalDefinition;
        INamedTypeSymbol compiledType = FindCompiledDeclaringType(edited.ContainingType);
        // Why no compiled type means nothing is lacking: the declaring type is itself new to the
        // Editor, and the introduced-type paths already decide what a body using it may do.
        if (compiledType == null)
        {
            return false;
        }

        foreach (ISymbol member in compiledType.GetMembers(edited.Name))
        {
            if (member is IEventSymbol compiledEvent
                && compiledEvent.IsStatic == edited.IsStatic
                && IsDeclaredAlike(compiledEvent.Type, edited.Type))
            {
                return false;
            }
        }

        return true;
    }

    // Why two forms: only the signature name tells the type parameters of the declaring type apart by
    // position, and only the display form has the names of tuple elements. A handler that reads one
    // of them is bound again against the compiled event, where the name may stand for another value.
    private static bool IsDeclaredAlike(ITypeSymbol compiled, ITypeSymbol edited)
    {
        return CecilTypeNames.ToSignatureComparisonName(compiled) == CecilTypeNames.ToSignatureComparisonName(edited)
            && compiled.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                == edited.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// Whether the compiled declaring type has a member of the event's name, whatever it is. The
    /// added-field store never takes such an event.
    /// </summary>
    internal bool ReplacesCompiledMember(IEventSymbol eventSymbol)
    {
        INamedTypeSymbol compiledType = FindCompiledDeclaringType(eventSymbol.ContainingType.OriginalDefinition);
        return compiledType != null && !compiledType.GetMembers(eventSymbol.Name).IsEmpty;
    }

    /// <summary>Whether an event's uses are rewritten to the added-field store.</summary>
    internal bool IsStoreBacked(IEventSymbol eventSymbol)
    {
        if (eventSymbol.DeclaringSyntaxReferences.IsEmpty)
        {
            return false;
        }

        return AddedEventStorePolicy.IsStoreBacked(
            eventSymbol,
            FindCompiledDeclaringType(eventSymbol.ContainingType.OriginalDefinition));
    }

    /// <summary>
    /// The compiled counterpart of a type the edit declares, looked up where this run serves that
    /// type, or null when the type is new to the Editor. Answers for any member's declaring type.
    /// </summary>
    internal INamedTypeSymbol FindCompiledDeclaringTypeOrNull(INamedTypeSymbol declaringType)
    {
        return FindCompiledDeclaringType(declaringType);
    }

    // Why not the subscribing type's compiled counterpart and its assembly: when a retained
    // artifact serves the subscribing type, that assembly is the artifact, which never holds a
    // type the patch target compiled. The declaring type is looked up where it is served instead:
    // the patch target first, then any artifact this run keeps.
    private INamedTypeSymbol FindCompiledDeclaringType(INamedTypeSymbol declaringType)
    {
        return _home.FindCompiledType(declaringType)
            ?? RetainedBodyEditHome.FindRunRetainedType(_sourceUnit, _semanticModel, declaringType);
    }
}
