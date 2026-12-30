using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// Maps the input declarations of a create or update calculation request to calculation inputs, so both
/// endpoints refuse an input kind the service does not have, and an input that leaves out a member its kind requires.
/// </summary>
public static class CalculationEntityInputMapper
{
    /// <summary>Maps input declarations to calculation inputs.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="dtos">The input declarations of the request.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>
    /// The inputs, or a validation failure naming the input and what was wrong: an input kind that is not offered, or a required member
    /// that is left out.
    /// </returns>
    [ReturnsResultCodes(21536, 21548, 91010)]
    public static Result<List<CalculationInput>> ToInputs<TOwner>(IEnumerable<CalculationEntityInputDto> dtos, ILogger<TOwner> logger)
    {
        var inputs = new List<CalculationInput>();
        foreach (var dto in dtos)
        {
            if (string.IsNullOrWhiteSpace(dto.InputKind) || CalculationInputKinds.ByName(dto.InputKind).Id == 0)
            {
                return Failure.From(CalculationEndpointLog<TOwner>.InputKindUnknown(logger, dto.InputAlias, dto.InputKind, OfferedKinds));
            }

            var absent = RequiredMemberLeftOut(dto);
            if (absent is { } required)
            {
                return Failure.From(CalculationEndpointLog<TOwner>.InputMemberRequired(logger, dto.InputAlias, dto.InputKind, required));
            }

            inputs.Add(new CalculationInput
            {
                Kind = CalculationInputKinds.ByName(dto.InputKind),
                DataSetName = dto.DataSetName,
                InputAlias = dto.InputAlias
            });
        }

        return Result<List<CalculationInput>>.Succeeded(inputs);
    }

    // The first member the kind declares as required that the input leaves out. A value is left out when it is null, empty or blank, unless
    // the kind declares that an empty value is a value: then only null is left out.
    private static string? RequiredMemberLeftOut(CalculationEntityInputDto dto)
    {
        var members = MembersOf(dto);
        return CalculationInputKinds.ByName(dto.InputKind).Settings
            .Where(setting => setting.IsRequired
                && IsLeftOut(members.Single(member => string.Equals(member.Name, setting.Name, StringComparison.OrdinalIgnoreCase)).Value, setting))
            .Select(setting => setting.Name)
            .FirstOrDefault();
    }

    private static bool IsLeftOut(string? value, CalculationSetting setting) => setting.AllowsEmpty ? value is null : string.IsNullOrWhiteSpace(value);

    // Every input member a request can carry, named as the kinds declare them.
    private static (string Name, string? Value)[] MembersOf(CalculationEntityInputDto dto) =>
    [
        ("dataSetName", dto.DataSetName),
    ];

    private static string OfferedKinds => string.Join(", ", CalculationInputKinds.All().Select(kind => kind.Name));
}
