using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.RowSources.FixedWidth;
using Fdw.Data.RowSources.FixedWidth.Abstractions;
using Fdw.Results;
using Moq;

namespace Fdw.Data.RowSources.RoundTrip.Tests;

/// <summary>A fixed-width container with fields that have no offset or no width (FDW-10454).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataIntegrity")]
public sealed class FixedWidthFieldsWithoutLayoutTests
{
    private static readonly (string Name, Dictionary<string, object>? Metadata)[] Partial =
    [
        ("Team", Layout(0, 5)),
        ("Wins", null),
        ("City", new(StringComparer.Ordinal) { ["StartIndex"] = 5 }),
        ("Coach", new(StringComparer.Ordinal) { ["Length"] = 5 }),
    ];

    [Fact]
    public void AReaderIsRefusedAndTheMessageListsTheFields() =>
        Refused(new FixedWidthRowSourceType().CreateOptions(Container(Partial)));

    [Fact]
    public void AWriterIsRefusedAndTheMessageListsTheFields() =>
        Refused(new FixedWidthRowWriterType().CreateOptions(Container(Partial)));

    [Fact]
    public void EveryFieldWithAnOffsetAndAWidthIsReadAndWritten()
    {
        var container = Container(("Team", Layout(0, 5)), ("Wins", Layout(5, 1)));

        var read = new FixedWidthRowSourceType().CreateOptions(container);
        var written = new FixedWidthRowWriterType().CreateOptions(container);

        read.IsSuccess.ShouldBeTrue();
        read.Value.ShouldBeOfType<FixedWidthRowSourceOptions>().Fields.Select(f => (f.Name, f.StartIndex, f.Length)).ShouldBe([("Team", 0, 5), ("Wins", 5, 1)]);
        written.IsSuccess.ShouldBeTrue();
        written.Value.ShouldBeOfType<FixedWidthRowWriterOptions>().Fields.Select(f => f.Name).ShouldBe(["Team", "Wins"]);
    }

    private static void Refused<T>(IGenericResult<T> options)
    {
        options.IsFailure.ShouldBeTrue();
        options.FirstFailureMessage().ShouldNotBeNull().Number.ShouldBe(61001);
        options.FailureReason().Message.ShouldContain("'teams' declares fields without a StartIndex or a Length: Wins, City, Coach;");
    }

    private static Dictionary<string, object> Layout(int start, int length) =>
        new(StringComparer.Ordinal) { ["StartIndex"] = start, ["Length"] = length };

    private static IStorageContainer Container(params (string Name, Dictionary<string, object>? Metadata)[] fields)
    {
        var declared = fields.Select(stated =>
        {
            var field = new Mock<IField>();
            field.Setup(f => f.Name).Returns(stated.Name);
            field.Setup(f => f.Metadata).Returns(stated.Metadata);
            return field.Object;
        }).ToList();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(declared);
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("teams");
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ContinueOnError"] = true,
            ["HasHeader"] = false,
            ["Trim"] = true,
        });
        container.Setup(c => c.Schema).Returns(schema.Object);
        return container.Object;
    }
}
