using System;
using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>A save or delete of something a run does.</summary>
/// <param name="Kind">The kind of content.</param>
/// <param name="Id">The durable id; empty for one not yet made.</param>
/// <param name="Before">The stored content; null for one being made.</param>
/// <param name="After">The content to be written; null for a delete.</param>
public sealed record RunContentChange(string Kind, Guid Id, IImplementationConfiguration? Before, IImplementationConfiguration? After);
