using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Configuration;

/// <summary>A domain record that carries a slug, as an organization's does (FDW-9992).</summary>
[GenerateMapper]
public sealed class SluggedDomainRecord : DomainConfiguration, ISluggedDomainConfiguration
{
    /// <inheritdoc/>
    public string Slug { get; set; } = string.Empty;
}
