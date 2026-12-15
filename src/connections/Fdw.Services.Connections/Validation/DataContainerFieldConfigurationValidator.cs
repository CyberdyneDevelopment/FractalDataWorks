using FluentValidation;
using Fdw.Validation;

namespace Fdw.Services.Connections.Validation;

/// <summary>
/// Validator for <see cref="DataContainerFieldConfiguration"/>.
/// </summary>
public sealed class DataContainerFieldConfigurationValidator : FdwConfigurationValidator<DataContainerFieldConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataContainerFieldConfigurationValidator"/> class.
    /// </summary>
    public DataContainerFieldConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .IsValidName(200);

        When(x => x.Description is not null, () =>
        {
            RuleFor(x => x.Description!)
                .HasNoControlCharacters();
        });
    }
}
