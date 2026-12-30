using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Each value is a string matching the request's pattern.</summary>
[TypeOption(typeof(StandInHandlers), "RegexPattern", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RegexPatternStandInHandler : StandInHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="RegexPatternStandInHandler"/> class.</summary>
    public RegexPatternStandInHandler()
        : base("RegexPattern")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20008)]
    public override Result Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger) =>
        Require(dataSetName, fieldName, "pattern", !string.IsNullOrEmpty(request.Pattern), logger);

    /// <inheritdoc />
    public override string? Generate(SetDataSetFieldStandInRequest request, Random random, int ordinal, IReadOnlyList<string>? drawFromDataSetCandidates)
        => RegexPatternGenerator.Generate(request.Pattern!, random);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<Dictionary<string, object?>>> Write(
        IDataGateway gateway, string dataStoreName, string pathName,
        DataSetFieldStandInConfiguration standIn, SetDataSetFieldStandInRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = new RegexPatternStandInConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = standIn.Name,
            DataSetFieldStandInId = standIn.Id,
            Pattern = request.Pattern!,
            CreateDate = now,
        };
        var saved = await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<RegexPatternStandInConfiguration>(row, replacesCurrent: true),
            new DataStoreTarget(dataStoreName, pathName, "RegexPatternStandIn"), cancellationToken).ConfigureAwait(false);
        return !saved.HasSucceeded(out _)
            ? saved.PassUp<Dictionary<string, object?>>()
            : Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(StringComparer.Ordinal) { ["pattern"] = row.Pattern });
    }
}
