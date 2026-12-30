using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Quality.Configuration;

namespace Fdw.Services.Quality.Commands;

/// <summary>The configuration command of the <c>GlossaryTermLinkedDataSet</c> child rows.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "GlossaryTermLinkedDataSet")]
public sealed class GlossaryTermLinkedDataSetConfigurationCommand : ConfigurationCommandBase<GlossaryTermLinkedDataSetConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="GlossaryTermLinkedDataSetConfigurationCommand"/> class.</summary>
    public GlossaryTermLinkedDataSetConfigurationCommand() : base("GlossaryTermLinkedDataSet") { }
}
