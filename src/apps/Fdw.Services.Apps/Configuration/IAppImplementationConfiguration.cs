using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Apps.Configuration;

/// <summary>An app as it is kept: its slug, the name a person sees and the services it is made of (FDW-9993).</summary>
public interface IAppImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the app's slug: the name an address uses, lower-case words joined by hyphens. Kept on the domain row.</summary>
    string Slug { get; set; }

    /// <summary>Gets or sets the name a person sees.</summary>
    string DisplayName { get; set; }

    /// <summary>Gets or sets the services the app is made of. Each states its place in <see cref="AppServiceConfiguration.Ordinal"/>; a save replaces the whole list.</summary>
    IList<AppServiceConfiguration> Services { get; set; }
}
