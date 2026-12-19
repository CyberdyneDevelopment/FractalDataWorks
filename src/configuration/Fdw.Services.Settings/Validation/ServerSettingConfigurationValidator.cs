using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using Fdw.Services.Settings.Configuration;
using Fdw.Validation;

namespace Fdw.Services.Settings.Validation;

/// <summary>
/// Validator for <see cref="ServerSettingImplementationConfiguration"/>.
/// </summary>
public sealed class ServerSettingConfigurationValidator : FdwConfigurationValidator<ServerSettingImplementationConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ServerSettingConfigurationValidator"/> class.
    /// </summary>
    public ServerSettingConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .IsValidSettingName(256);

        RuleFor(x => x.SettingValue)
            .NotEmpty()
            .WithMessage("SettingValue is required");

        // A Boolean setting only a platform administrator writes is a switch the platform reads on every use (FDW-8429): a value that is neither true nor
        // false would fail those reads, so it is refused at the write.
        When(x => SettingDefinitions.TryGet(x.Name, out var definition) && definition.PlatformAdministratorOnly
            && string.Equals(definition.DataType, "Boolean", System.StringComparison.Ordinal), () =>
        {
            RuleFor(x => x.SettingValue)
                .Must(value => bool.TryParse(value, out _))
                .WithMessage("SettingValue of this setting must be true or false");
        });

        // A setting held to a set of choices (FDW-8428) is read on every use, so a value that is none of them would fail every one of those reads until it was
        // fixed: it is refused at the write, and the refusal lists the choices.
        When(x => SettingDefinitions.TryGet(x.Name, out var definition) && definition.AllowedValues is not null, () =>
        {
            RuleFor(x => x.SettingValue)
                .Must((row, value) => AllowedValuesOf(row.Name).Contains(value, StringComparer.Ordinal))
                .WithMessage(row => $"SettingValue of {row.Name} must be one of: {string.Join(", ", AllowedValuesOf(row.Name))}");
        });

        RuleFor(x => x.DataType)
            .NotEmpty()
            .WithMessage("DataType is required")
            .MaximumLength(64)
            .WithMessage("DataType must not exceed 64 characters");

        When(x => x.Description is not null, () =>
        {
            RuleFor(x => x.Description!)
                .HasNoControlCharacters();
        });

        When(x => x.MinValue is not null, () =>
        {
            RuleFor(x => x.MinValue!)
                .MaximumLength(256)
                .WithMessage("MinValue must not exceed 256 characters");
        });

        When(x => x.MaxValue is not null, () =>
        {
            RuleFor(x => x.MaxValue!)
                .MaximumLength(256)
                .WithMessage("MaxValue must not exceed 256 characters");
        });
    }

    // What the setting may state, or nothing when it is held to no set of choices; only read behind the rule that applies when it is.
    private static IReadOnlyList<string> AllowedValuesOf(string name) =>
        SettingDefinitions.TryGet(name, out var definition) && definition.AllowedValues is { } allowed ? allowed : [];
}
