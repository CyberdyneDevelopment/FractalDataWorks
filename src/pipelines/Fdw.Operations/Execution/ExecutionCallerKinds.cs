using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Execution;

/// <summary>The kinds of caller whose reach among rows that carry a tenant differs (FDW-8429).</summary>
[TypeCollection(typeof(ExecutionCallerKindBase), typeof(IExecutionCallerKind), typeof(ExecutionCallerKinds))]
[ExcludeFromCodeCoverage]
public abstract partial class ExecutionCallerKinds : TypeCollectionBase<ExecutionCallerKindBase, IExecutionCallerKind> { }
