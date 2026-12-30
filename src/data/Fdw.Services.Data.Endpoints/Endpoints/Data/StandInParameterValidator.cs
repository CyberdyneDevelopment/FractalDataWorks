using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Confirms a request supplies the parameters its chosen strategy requires.</summary>
internal static class StandInParameterValidator
{
    /// <summary>Confirms every required parameter for <paramref name="strategy"/> is present on <paramref name="request"/>.</summary>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Validate(string dataSetName, string fieldName, string strategy, SetDataSetFieldStandInRequest request, ILogger logger)
    {
        var handler = StandInHandlers.For(dataSetName, fieldName, strategy, logger);
        return !handler.HasSucceeded(out var handlerValue) ? handler.PassUp() : handlerValue!.Validate(dataSetName, fieldName, request, logger);
    }
}
