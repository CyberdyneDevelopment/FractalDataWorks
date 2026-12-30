using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.DataTests;

/// <summary>The data test service types a host registers.</summary>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(DataTestServiceTypeBase),
    typeof(IDataTestServiceType),
    typeof(DataTestServiceTypes),
    ServiceCategory = "DataTests",
    RestrictToCurrentCompilation = true)]
public partial class DataTestServiceTypes : ServiceTypeCollectionBase<DataTestServiceTypeBase, IDataTestServiceType>
{
    /// <summary>Gets the connection data test suite configuration is kept on.</summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// Gets or sets how many submitted runs a host runs at once; a submit over it is refused. Changed before Register; a value the
    /// configuration states under <c>Testing:DataTestRuns:MaxRunsAtOnce</c> is used in its place.
    /// </summary>
    public static int MaxRunsAtOnce { get; set; } = 4;
}
