using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Quality.Configuration;

namespace Fdw.Services.Quality.Commands;

/// <summary>The configuration command of the <c>DataSetAnnotationFieldBusinessName</c> child rows.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataSetAnnotationFieldBusinessName")]
public sealed class DataSetAnnotationFieldBusinessNameConfigurationCommand : ConfigurationCommandBase<DataSetAnnotationFieldBusinessNameConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataSetAnnotationFieldBusinessNameConfigurationCommand"/> class.</summary>
    public DataSetAnnotationFieldBusinessNameConfigurationCommand() : base("DataSetAnnotationFieldBusinessName") { }
}
