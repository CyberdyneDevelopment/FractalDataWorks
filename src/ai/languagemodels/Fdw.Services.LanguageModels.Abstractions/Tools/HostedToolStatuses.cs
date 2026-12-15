using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>
/// The TypeCollection of where a call of a tool the provider runs itself stands: still running, done, or failed. A consumer's own provider package adds options
/// in its own assembly.
/// </summary>
[TypeCollection(typeof(HostedToolStatusBase), typeof(IHostedToolStatus), typeof(HostedToolStatuses))]
[ExcludeFromCodeCoverage]
public abstract partial class HostedToolStatuses : TypeCollectionBase<HostedToolStatusBase, IHostedToolStatus>
{
}
