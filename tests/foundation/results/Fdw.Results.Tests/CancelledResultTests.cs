namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6060: the cancelled definition holds the code 10010 (band 1, Warning severity as RESULTCODE-CATALOG.md says) and the client text and
/// HTTP status a cancelled result is answered with.
/// </summary>
public sealed class CancelledResultTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCodeIs10010InBand1WithWarningSeverity()
    {
        var code = ResultsResultCodes.ByName("Cancelled");

        CancelledResult.ResultCode.ShouldBe(10010);
        code.Id.ShouldBe(10010);
        code.EventId.ShouldBe(10010);
        code.Code.ShouldBe("RESULTS-10010");
        code.Domain.ShouldBe("RESULTS");
        code.Name.ShouldBe("Cancelled");
        code.Severity.Name.ShouldBe("Warning");
        code.IsRetryable.ShouldBeFalse();
        ResultCategories.ById(code.Id / 10000).Name.ShouldBe("Success");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheClientTextAndTheHttpStatusAreDeclaredMembers()
    {
        CancelledResult.HttpStatus.ShouldBe(499);
        CancelledResult.ClientMessage.ShouldNotBeNullOrWhiteSpace();
        ResultsResultCodes.ByName("Cancelled").MessageTemplate.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCodeIsAnOptionOfTheResultCodeCollectionReachedByNameOrById()
    {
        ResultsResultCodes.ByName("Cancelled").ShouldBeOfType<CancelledResult>();
        ResultsResultCodes.ById(CancelledResult.ResultCode).ShouldBeSameAs(ResultsResultCodes.ByName("Cancelled"));
        ResultsResultCodes.All().ShouldContain(option => option.Id == CancelledResult.ResultCode);
    }
}
