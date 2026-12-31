using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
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

/// <summary>Each value is one of the request's values, picked by weight.</summary>
[TypeOption(typeof(StandInHandlers), "WeightedPick", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WeightedPickStandInHandler : StandInHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="WeightedPickStandInHandler"/> class.</summary>
    public WeightedPickStandInHandler()
        : base("WeightedPick")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20008)]
    public override Result Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger) =>
        Require(dataSetName, fieldName, "values", request.Values is { Count: > 0 }, logger);

    /// <inheritdoc />
    [SuppressMessage("Security", "SCS0005:Weak random number generator", Justification = "Generates sample/preview data, not security-sensitive")]
    public override string? Generate(SetDataSetFieldStandInRequest request, Random random, int ordinal, IReadOnlyList<string>? drawFromDataSetCandidates)
    {
        var options = request.Values!;
        var totalWeight = options.Sum(o => o.Weight);
        var roll = random.Next(0, Math.Max(totalWeight, 1));
        var cumulative = 0;
        foreach (var option in options.OrderBy(o => o.Ordinal))
        {
            cumulative += option.Weight;
            if (roll < cumulative) return option.Value;
        }

        return options[^1].Value;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<Dictionary<string, object?>>> Write(
        IDataGateway gateway, string dataStoreName, string pathName,
        DataSetFieldStandInConfiguration standIn, SetDataSetFieldStandInRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var pick = new WeightedPickStandInConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = standIn.Name,
            DataSetFieldStandInId = standIn.Id,
            CreateDate = now,
        };
        var pickSaved = await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<WeightedPickStandInConfiguration>(pick, replacesCurrent: true),
            new DataStoreTarget(dataStoreName, pathName, "WeightedPickStandIn"), cancellationToken).ConfigureAwait(false);
        if (!pickSaved.HasSucceeded(out _)) return pickSaved.PassUp<Dictionary<string, object?>>();

        var valueTarget = new DataStoreTarget(dataStoreName, pathName, "WeightedPickStandInValue");
        foreach (var option in request.Values!)
        {
            var valueRow = new WeightedPickStandInValueConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = $"{pick.Name}:{option.Ordinal}",
                WeightedPickStandInId = pick.Id,
                Value = option.Value,
                Weight = option.Weight,
                Ordinal = option.Ordinal,
                CreateDate = now,
            };
            var valueSaved = await gateway.Execute<ConfigurationWriteResult>(
                new ConfigurationSaveCommand<WeightedPickStandInValueConfiguration>(valueRow, replacesCurrent: true), valueTarget, cancellationToken).ConfigureAwait(false);
            if (!valueSaved.HasSucceeded(out _)) return valueSaved.PassUp<Dictionary<string, object?>>();
        }

        return Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["values"] = request.Values.Select(v => new { v.Value, v.Weight, v.Ordinal }).ToList(),
        });
    }
}
