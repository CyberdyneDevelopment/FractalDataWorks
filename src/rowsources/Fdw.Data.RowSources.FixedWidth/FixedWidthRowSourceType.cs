using Fdw.Results;
using Fdw.Data.Abstractions;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Fdw.Collections.Attributes;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.RowSources.FixedWidth.Abstractions;

// ReSharper disable once RedundantUsingDirective
using Fdw.Data.RowSources;

namespace Fdw.Data.RowSources.FixedWidth;

/// <summary>
/// TypeOption for fixed-width (fixed-length) stream row sources, backed by RecordParser.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RecordSourceTypes), "FixedWidth")]
public sealed class FixedWidthRowSourceType : RecordSourceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FixedWidthRowSourceType"/> class.
    /// </summary>
    public FixedWidthRowSourceType() : base("FixedWidth")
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
    public override string Format => "FixedWidth";

    /// <inheritdoc />
    public override IRowSourceReader CreateReader(Stream content, RowSourceOptions options)
        => new FixedWidthStreamRowSource(content, options as FixedWidthRowSourceOptions ?? throw new ArgumentException("The FixedWidth format reads with FixedWidthRowSourceOptions.", nameof(options)));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<RowSourceOptions> CreateOptions(IStorageContainer container)
    {
        var choices = Choices(container);
        var options = choices.Result<RowSourceOptions>(new FixedWidthRowSourceOptions
        {
            ContinueOnError = choices.Flag(ContinueOnErrorKey),
            HasHeader = choices.Flag("HasHeader"),
            Trim = choices.Flag("Trim"),
            Fields = FixedWidthField.FromContainer(container),
            BufferSize = BufferSize,
        });
        return options.IsSuccess && FixedWidthField.Refusal(container, Format) is { } refusal
            ? Failure.From(refusal)
            : options;
    }

    /// <inheritdoc />
    public override IRecordSource<DataRecord> Create(RecordSourceContext context)
        => CreateRowSource(context);
}
