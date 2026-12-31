using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>A <c>NullLogger.Instance</c> that flows into a slot or stands beside a logger, so it takes that one's owner.</summary>
/// <param name="Document">The document.</param>
/// <param name="TypeName">The word <c>NullLogger</c>.</param>
/// <param name="Target">The key of the slot; <see langword="null"/> when it is passed to a Log class or to a member of a package.</param>
/// <param name="Beside">The logger it stands in for, as in <c>logger ?? NullLogger.Instance</c>; <see langword="null"/> when it stands alone.</param>
/// <param name="Inside">The class that declares the slot, constructed as this place has it.</param>
/// <param name="Wanted">The owner that a package's member takes, when it is passed to one; <see langword="null"/> otherwise.</param>
internal sealed record NullLoggerUse(DocumentId Document, SimpleNameSyntax TypeName, string? Target, LoggerUse? Beside, INamedTypeSymbol? Inside, Owner? Wanted);
