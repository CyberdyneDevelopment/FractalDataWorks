using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// The answer of a read for one item that may have none (FDW-9505), such as <see cref="IExecutionTracker.Last"/>.
/// </summary>
/// <param name="Found">The item found, or empty when there is none. Never null.</param>
public sealed record ExecutionItemFound(IReadOnlyList<IExecutionItem> Found);
