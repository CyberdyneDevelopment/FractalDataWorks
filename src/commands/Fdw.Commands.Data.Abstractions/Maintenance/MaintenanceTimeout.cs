using System;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>The timeout of a maintenance command (FDW-10372).</summary>
/// <param name="Length">The longest one statement may run, longer than zero.</param>
/// <param name="Owner">Who set it, in the words a failure uses, for example <c>step 'Nightly indexes'</c>.</param>
public sealed record MaintenanceTimeout(TimeSpan Length, string Owner);
