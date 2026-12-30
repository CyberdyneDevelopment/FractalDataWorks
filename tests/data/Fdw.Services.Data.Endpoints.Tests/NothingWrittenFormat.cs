using System;
using System.Collections.Generic;
using System.IO;
using Fdw.Collections.Attributes;
using Fdw.Data.RowSources;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>A record format that takes any request and refuses to write. Registered by <see cref="NothingWrittenFormatRegistration"/>.</summary>
[TypeOption(typeof(RecordWriterTypes), FormatName)]
public sealed class NothingWrittenFormat : RecordWriterTypeBase
{
    /// <summary>The format's name.</summary>
    public const string FormatName = "NothingWritten";

    /// <summary>The media type a request accepts to get it.</summary>
    public const string AcceptedMediaType = "application/x-nothing-written";

    /// <summary>Initializes a new instance of the <see cref="NothingWrittenFormat"/> class.</summary>
    public NothingWrittenFormat() : base(FormatName) { }

    /// <inheritdoc />
    public override string Format => FormatName;

    /// <inheritdoc />
    public override string MediaType => AcceptedMediaType;

    /// <inheritdoc />
    public override string FileExtension => "none";

    /// <inheritdoc />
    public override Result<RowWriterOptions> CreateOptions(IReadOnlyList<string> columns, IReadOnlyDictionary<string, object> stated, string owner)
        => Result<RowWriterOptions>.Succeeded(new RowWriterOptions { Columns = [.. columns] });

    /// <inheritdoc />
    public override IRecordWriter<DataRecord> CreateWriter(TextWriter target, RowWriterOptions options)
        => throw new InvalidOperationException("A cancelled read must answer before a record is written.");
}
