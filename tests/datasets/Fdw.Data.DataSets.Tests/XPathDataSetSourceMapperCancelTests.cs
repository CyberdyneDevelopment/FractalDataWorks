using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// FDW-6830: a transform step that was cancelled ends the mapping as the cancel (result code 10010), never as "the transform step failed".
/// </summary>
public sealed class XPathDataSetSourceMapperCancelTests
{
    private static DataSetSourceMapperContext OneRecord(params SourceFieldTransformation[] transformations)
        => new(
            "<Report><Row><Name>Ada</Name></Row></Report>",
            "application/xml",
            "//Row",
            [new SourceFieldMapping { LogicalFieldName = "Name", PhysicalFieldName = "Name", Transformations = transformations }]);

    // The same record without the step maps, so the cancel below is the step's and not a payload or selector the mapper could not read.
    [Fact]
    public async Task ARecordWithNoTransformStepIsMapped()
    {
        var result = await new XPathDataSetSourceMapper().MapRecords(OneRecord(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var records).ShouldBeTrue();
        records.ShouldNotBeNull().Count.ShouldBe(1);
        records[0]["Name"].ShouldBe("Ada");
    }

    [Fact]
    public async Task ACancelledTransformStepPassesTheCancelUp()
    {
        var result = await new XPathDataSetSourceMapper().MapRecords(
            OneRecord(new SourceFieldTransformation { TransformType = CancelledFieldTransformer.OptionName }),
            TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
