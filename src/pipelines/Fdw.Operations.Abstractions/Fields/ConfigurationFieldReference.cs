using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>What a Reference field points at (FDW-9675): the items a picker offers.</summary>
/// <param name="Domain">The kind of item, an option of <see cref="ConfigurationReferenceDomains"/>.</param>
/// <param name="Types">The types of item that are offered, for a domain whose items have types (an evaluation's type); empty when every item is.</param>
public sealed record ConfigurationFieldReference(IConfigurationReferenceDomain Domain, IReadOnlyList<string> Types);
