using System.Linq;
using Microsoft.Extensions.Logging;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Logging;
using Fdw.Services.Results;

namespace Fdw.Services;

/// <summary>
/// The one way a configuration's declared slot placeholder fields are filled (FDW-8433): on a copy, where the configuration is used.
/// </summary>
/// <remarks>
/// The domain provider that builds a member calls this for every member. Code that reads a declared field from a configuration it got from a configuration provider,
/// without building the member, calls it before it uses the field.
/// </remarks>
public static class SlotPlaceholderFilling
{
    /// <summary>
    /// Answers the configuration itself when no declared field states a placeholder; otherwise a copy with each such field filled, so the configuration that was
    /// read keeps the text its row states (a save of it writes the placeholder, never the filled value).
    /// </summary>
    /// <typeparam name="TConfiguration">The configuration the reader works with.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="configuration">The configuration as it was read.</param>
    /// <param name="slotValues">What fills a placeholder, or <see langword="null"/> where the host registers none: a configuration that states one is then refused.</param>
    /// <param name="identifier">The configuration's name or id, for the failure and the trace.</param>
    /// <param name="reader">Who reads the configuration, for the failure.</param>
    /// <param name="logger">The reader's logger.</param>
    /// <returns>
    /// The configuration to use; <c>SERVICES-61090</c> when there is nothing to fill with; the failure naming the row, the field and the name when a name is stated
    /// by neither the slot file nor the environment, or by both.
    /// </returns>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<TConfiguration> FillOnACopy<TConfiguration, TOwner>(
        TConfiguration configuration, ISlotValues? slotValues, string identifier, string reader, ILogger<TOwner> logger)
        where TConfiguration : class, IImplementationConfiguration
    {
        if (configuration is not ISlotPlaceholderConfiguration declaring
            || !declaring.SlotPlaceholderFields.Any(field => SlotPlaceholderText.IsStatedIn(field.Read())))
        {
            return Result<TConfiguration>.Succeeded(configuration);
        }

        if (slotValues is null)
        {
            return Failure.From(ServicesResultCodes.ByName("SlotValuesUnavailable"),
                logger, ResultDetails.Create("Identifier", identifier, "Provider", reader));
        }

        var copy = declaring.CopyForSlotValues();
        if (copy is not TConfiguration usable)
        {
            return Failure.From(ServicesResultCodes.ByName("InvalidConfigurationType"),
                logger, ResultDetails.Create("Provider", reader, "ExpectedType", typeof(TConfiguration).Name, "ActualType", copy.GetType().Name));
        }

        foreach (var field in copy.SlotPlaceholderFields)
        {
            if (field.Read() is not { } text || !SlotPlaceholderText.IsStatedIn(text))
                continue;

            var filled = slotValues.Fill(text, $"Configuration '{configuration.Name}' ({configuration.Implementation}) field {field.Name}");
            if (!filled.HasSucceeded(out var filledValue) || filledValue is not { } value)
                return filled.PassUp<TConfiguration>();

            field.Write(value);
        }

        ServiceLogger<TOwner>.SlotFieldsFilled(logger, identifier);
        return Result<TConfiguration>.Succeeded(usable);
    }
}
