using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// What: one added field's store/const/unavailable binding used by skip evaluation and rewrite.
/// </summary>
internal sealed class AddedFieldBinding
{
    // The edited file that declared this field. A group run classifies fields from several
    // files into one catalog, and each file reports only its own added names.
    public string SourceProjectRelativePath { get; set; }

    public string FieldKey { get; set; }

    public string SyntaxKey { get; set; }

    public string FieldName { get; set; }

    public ITypeSymbol FieldType { get; set; }

    public bool IsStatic { get; set; }

    public bool IsConst { get; set; }

    // A field-like event kept in the store: '+=' and '-=' combine delegates instead of adding.
    public bool IsEvent { get; set; }

    // Why only recorded, never warned about here: whether the field ever becomes active is
    // decided by the Editor's apply, so the Editor is what names it.
    public bool HasSerializationAttribute { get; set; }

    public object ConstantValue { get; set; }

    // As the source spells it, which is what an edit of it is compared by.
    public ExpressionSyntax Initializer { get; set; }

    // The initializer as the store runs it, outside the member it belongs to.
    public ExpressionSyntax InitializerToRun { get; set; }

    public WorkerReason UnavailableReason { get; set; }

    public bool IsStoreRewriteable => UnavailableReason == null && !IsConst;
}
