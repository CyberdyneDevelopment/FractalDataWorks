using System.Collections.Generic;
using Fdw.Data.Abstractions;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>What <see cref="UpdateScope"/> decided for one update: the fields it writes, or why it may not run.</summary>
/// <param name="Fields">The fields the update writes; empty when it is refused.</param>
/// <param name="Problem">Why the update may not run, or <see langword="null"/> when it may.</param>
public readonly record struct UpdateFieldChoice(IReadOnlyList<IField> Fields, string? Problem);
