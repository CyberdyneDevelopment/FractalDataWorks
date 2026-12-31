using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>A logger that flows into a slot.</summary>
/// <param name="Document">The document.</param>
/// <param name="Syntax">The expression that gives the logger.</param>
/// <param name="Target">The key of the slot it flows into; <see langword="null"/> when it is passed to a Log class or to a member of a package.</param>
/// <param name="Typed">The owner its type has; <see langword="null"/> when it is plain today.</param>
/// <param name="From">The key of the slot it is read from; <see langword="null"/> when it comes from none.</param>
/// <param name="Inside">The class that declares the slot it flows into, constructed as this place has it.</param>
/// <param name="Wanted">The owner that a package's member takes, when it is passed to one; <see langword="null"/> otherwise.</param>
internal sealed record LoggerUse(DocumentId Document, ExpressionSyntax Syntax, string? Target, Owner? Typed, string? From, INamedTypeSymbol? Inside, Owner? Wanted);
