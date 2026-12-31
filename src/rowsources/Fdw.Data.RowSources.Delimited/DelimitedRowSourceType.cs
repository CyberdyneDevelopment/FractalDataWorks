using Fdw.Results;
using Fdw.Data.Abstractions;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Fdw.Collections.Attributes;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.RowSources.Delimited.Abstractions;

// ReSharper disable once RedundantUsingDirective
using Fdw.Data.RowSources;

namespace Fdw.Data.RowSources.Delimited;

/// <summary>
/// TypeOption for delimited (CSV / variable-length) stream row sources, backed by RecordParser.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RecordSourceTypes), "Delimited")]
public sealed class DelimitedRowSourceType : RecordSourceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DelimitedRowSourceType"/> class.
    /// </summary>
    public DelimitedRowSourceType() : base("Delimited")
    {
        BufferSize = 16 * 1024;
    }

    /// <inheritdoc />
    /// <remarks>Reads lines through a StreamReader as the stream is read. (FDW-4967)</remarks>
    public override bool ParsesIncrementally => true;

    /// <inheritdoc />
    public override bool SupportsSync => true;

    /// <inheritdoc />
    public override bool SupportsAsync => false;

    /// <inheritdoc />
    public override bool SupportsReset => false;

    /// <inheritdoc />
    public override int TypicalAllocationsPerRow => 1;

    /// <inheritdoc />
    public override string Format => "Delimited";

    /// <inheritdoc />
    public override IRowSourceReader CreateReader(Stream content, RowSourceOptions options)
        => new DelimitedStreamRowSource(content, options as DelimitedRowSourceOptions ?? throw new ArgumentException("The Delimited format reads with DelimitedRowSourceOptions.", nameof(options)));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<RowSourceOptions> CreateOptions(IStorageContainer container)
    {
        var choices = Choices(container);
        return choices.Result<RowSourceOptions>(new DelimitedRowSourceOptions
        {
            ContinueOnError = choices.Flag(ContinueOnErrorKey),
            HasHeader = choices.Flag("HasHeader"),
            Separator = choices.Text("Separator"),
            ContainsQuotedFields = choices.Flag("ContainsQuotedFields"),
            Trim = choices.Flag("Trim"),
            Columns = choices.Columns(ContainerRowMetadata.FieldNames(container), "field"),
            BufferSize = BufferSize,
        });
    }

    /// <inheritdoc />
    public override IRecordSource<DataRecord> Create(RecordSourceContext context)
        => CreateRowSource(context);
}
