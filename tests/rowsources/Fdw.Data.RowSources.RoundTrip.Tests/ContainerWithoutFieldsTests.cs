using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.RowSources.Delimited;
using Fdw.Data.RowSources.Delimited.Abstractions;
using Fdw.Data.RowSources.FixedWidth;
using Fdw.Data.RowSources.Json;
using Fdw.Data.RowSources.Xml;
using Fdw.Results;
using Moq;

namespace Fdw.Data.RowSources.RoundTrip.Tests;

/// <summary>A container that declares no fields, in every file format (FDW-10451).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataIntegrity")]
public sealed class ContainerWithoutFieldsTests
{
    private const string NoField = "'teams' declares no field;";
    private const string NoFixedWidthField = "'teams' declares no field with a StartIndex and a Length;";

    [Fact]
    public void ADelimitedReaderIsRefused() => Refused(new DelimitedRowSourceType().CreateOptions(Container()), NoField);

    [Fact]
    public void AnExcelReaderIsRefused() => Refused(new XlsxRowSourceType().CreateOptions(Container()), NoField);

    [Fact]
    public void AFixedWidthReaderIsRefused() => Refused(new FixedWidthRowSourceType().CreateOptions(Container()), NoFixedWidthField);

    [Fact]
    public void ADelimitedWriterIsRefused() => Refused(new DelimitedRowWriterType().CreateOptions(Container()), NoField);

    [Fact]
    public void AnExcelWriterIsRefused() => Refused(new XlsxRowWriterType().CreateOptions(Container()), NoField);

    [Fact]
    public void AFixedWidthWriterIsRefused() => Refused(new FixedWidthRowWriterType().CreateOptions(Container()), NoFixedWidthField);

    [Fact]
    public void AnXmlWriterIsRefused() => Refused(new XmlRowWriterType().CreateOptions(Container()), NoField);

    [Fact]
    public void AFormatWhoseRecordsHoldTheirFieldNamesIsRead()
    {
        new JsonRowSourceType().CreateOptions(Container()).IsSuccess.ShouldBeTrue();
        new JsonLinesRowSourceType().CreateOptions(Container()).IsSuccess.ShouldBeTrue();
        new XmlRowSourceType().CreateOptions(Container()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AContainerWithFieldsGivesItsColumns()
    {
        var options = new DelimitedRowSourceType().CreateOptions(Container("Team", "Wins"));

        options.IsSuccess.ShouldBeTrue();
        options.Value.ShouldBeOfType<DelimitedRowSourceOptions>().Columns.ShouldBe(["Team", "Wins"]);
    }

    [Fact]
    public void AChoiceTheContainerLeavesOutIsReportedBeforeItsFields()
    {
        var options = new DelimitedRowSourceType().CreateOptions(Container(new Dictionary<string, object>(System.StringComparer.Ordinal)));

        options.IsFailure.ShouldBeTrue();
        options.FailureReason().Message.ShouldContain("ContinueOnError");
    }

    private static void Refused<T>(IGenericResult<T> options, string reason)
    {
        options.IsFailure.ShouldBeTrue();
        options.FirstFailureMessage().ShouldNotBeNull().Number.ShouldBe(61000);
        options.FailureReason().Message.ShouldContain(reason);
    }

    private static IStorageContainer Container(params string[] fields) => Container(
        new Dictionary<string, object>(System.StringComparer.Ordinal)
        {
            ["ContinueOnError"] = true,
            ["HasHeader"] = true,
            ["Separator"] = ",",
            ["ContainsQuotedFields"] = true,
            ["Trim"] = false,
            ["QuoteChar"] = "\"",
            ["WriteByteOrderMark"] = false,
            ["NeutralizeFormulas"] = false,
            ["SheetName"] = "Data",
            ["PropertyNameCaseInsensitive"] = true,
            ["FlattenNestedObjects"] = false,
            ["UseElementContent"] = true,
            ["IncludeAttributes"] = true,
            ["RootElementName"] = "Rows",
            ["RowElementName"] = "Row",
            ["OmitXmlDeclaration"] = true,
        },
        fields);

    private static IStorageContainer Container(IReadOnlyDictionary<string, object> stated, params string[] fields)
    {
        var declared = fields.Select(name =>
        {
            var field = new Mock<IField>();
            field.Setup(f => f.Name).Returns(name);
            return field.Object;
        }).ToList();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(declared);
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("teams");
        container.Setup(c => c.Metadata).Returns(stated);
        container.Setup(c => c.Schema).Returns(schema.Object);
        return container.Object;
    }
}
