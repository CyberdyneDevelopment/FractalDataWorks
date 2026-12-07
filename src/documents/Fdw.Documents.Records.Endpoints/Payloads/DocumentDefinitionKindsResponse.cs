using System.Collections.Generic;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>The kinds of document definition the definition routes take as <c>{Kind}</c>.</summary>
public sealed class DocumentDefinitionKindsResponse
{
    /// <summary>Gets or sets the kinds' names, in the order <see cref="DocumentDefinitionKinds"/> holds them.</summary>
    public IReadOnlyList<string> Kinds { get; set; } = [];
}
