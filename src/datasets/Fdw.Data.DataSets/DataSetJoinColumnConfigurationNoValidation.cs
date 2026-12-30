using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>States that <see cref="DataSetJoinColumnConfiguration"/> has no validator of its own, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DataSetJoinColumnConfiguration")]
public sealed class DataSetJoinColumnConfigurationNoValidation : UnvalidatedConfiguration<DataSetJoinColumnConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataSetJoinColumnConfigurationNoValidation"/> class.</summary>
    public DataSetJoinColumnConfigurationNoValidation()
        : base("DataSetJoinColumnConfiguration", "A pair is checked with its join and its data set: JoinedDataSetRules and CompoundMappingRules check every pair before the data set is saved and again before it is read.")
    {
    }
}
