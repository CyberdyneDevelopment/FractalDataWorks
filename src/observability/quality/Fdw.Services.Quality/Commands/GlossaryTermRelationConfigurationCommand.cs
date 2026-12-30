using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Quality.Configuration;

namespace Fdw.Services.Quality.Commands;

/// <summary>The configuration command of the <c>GlossaryTermRelation</c> child rows.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "GlossaryTermRelation")]
public sealed class GlossaryTermRelationConfigurationCommand : ConfigurationCommandBase<GlossaryTermRelationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="GlossaryTermRelationConfigurationCommand"/> class.</summary>
    public GlossaryTermRelationConfigurationCommand() : base("GlossaryTermRelation") { }
}
