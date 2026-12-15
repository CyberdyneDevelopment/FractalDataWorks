using FluentValidation;
using Fdw.Services.Pipelines.Clients.Configuration;
using Fdw.Validation;

namespace Fdw.Services.Pipelines.Clients.Validation;

/// <summary>
/// Validator for <see cref="PipelineJobDispatchConfiguration"/>: the row names the connection this host's pipeline job requests go to
/// when the caller names none.
/// </summary>
/// <remarks>The connection is required: nothing stands behind this row, so nothing is defaulted.</remarks>
public sealed class PipelineJobDispatchConfigurationValidator : FdwConfigurationValidator<PipelineJobDispatchConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchConfigurationValidator"/> class.</summary>
    public PipelineJobDispatchConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required")
            .MaximumLength(256)
            .WithMessage("Name must not exceed 256 characters");

        RuleFor(x => x.Domain)
            .NotEmpty()
            .WithMessage("Domain is required")
            .MaximumLength(100)
            .WithMessage("Domain must not exceed 100 characters");

        RuleFor(x => x.Implementation)
            .NotEmpty()
            .WithMessage("Implementation is required")
            .MaximumLength(100)
            .WithMessage("Implementation must not exceed 100 characters");

        RuleFor(x => x.DefaultConnectionName)
            .NotEmpty()
            .WithMessage("DefaultConnectionName is required: the HTTP connection this host's pipeline job requests go to")
            .MaximumLength(200)
            .WithMessage("DefaultConnectionName must not exceed 200 characters");
    }
}
