using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>A call whose type arguments have to be written once its method takes an owner: it writes the others already, or passes no logger to work it out from.</summary>
/// <param name="Document">The document.</param>
/// <param name="Name">The name of the method at the call.</param>
/// <param name="Method">The method, constructed as the call has it.</param>
/// <param name="Target">The key of the slot that is its logger.</param>
/// <param name="Logger">The logger it passes; <see langword="null"/> when it passes none.</param>
internal sealed record OwnerCall(DocumentId Document, SimpleNameSyntax Name, IMethodSymbol Method, string Target, LoggerUse? Logger);
