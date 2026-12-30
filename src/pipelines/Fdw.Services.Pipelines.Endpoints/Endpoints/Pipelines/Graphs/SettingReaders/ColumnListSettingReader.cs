using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>A list of columns.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SettingReaders), "ColumnList")]
public sealed class ColumnListSettingReader : SettingReaderBase
{
    /// <summary>Initializes a new instance of the <see cref="ColumnListSettingReader"/> class.</summary>
    public ColumnListSettingReader()
        : base("ColumnList", "ColumnList")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20003)]
    public override Result Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
        => GraphPayloadReader.ReadColumns(component, setting.Name, value, logger);
}
