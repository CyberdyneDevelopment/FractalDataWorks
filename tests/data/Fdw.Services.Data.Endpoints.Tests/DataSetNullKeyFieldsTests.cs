using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>FDW-11214: a data set request that states "keyFields": null states no keys.</summary>
public sealed class DataSetNullKeyFieldsTests
{
    [Fact]
    [Trait("Priority", "P1")]
    public void ANullListOfKeysMapsToNoKeys()
    {
        var mapped = DataSetQueryHelper.MapKeyFields(null!, [], new DataSetRequestValues("Orders", NullLogger.Instance));

        mapped.ShouldHaveSucceeded().ShouldNotBeNull().ShouldBeEmpty();
    }
}
