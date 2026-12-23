using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Quality.Configuration;

namespace Fdw.Services.Quality.Commands;

/// <summary>The configuration command of the <c>DataSetAnnotationFieldDescription</c> child rows.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataSetAnnotationFieldDescription")]
public sealed class DataSetAnnotationFieldDescriptionConfigurationCommand : ConfigurationCommandBase<DataSetAnnotationFieldDescriptionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataSetAnnotationFieldDescriptionConfigurationCommand"/> class.</summary>
    public DataSetAnnotationFieldDescriptionConfigurationCommand() : base("DataSetAnnotationFieldDescription") { }
}
