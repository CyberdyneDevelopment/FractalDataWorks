using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Apps.Configuration;

/// <summary>The domain row of an app: the fields a list of apps shows (FDW-9993). It carries a slug, so an app is found by its name or its slug (FDW-10001).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class AppDomainConfiguration : DomainConfiguration, ISluggedDomainConfiguration
{
    /// <summary>Gets or sets the app's slug: the name an address uses.</summary>
    public string Slug { get; set; } = string.Empty;
}
