using System;
using System.Linq;
using Fdw.Services.Apps.Configuration;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.Apps.Validators;

/// <summary>What an app states before it is written; nothing here is assumed for it.</summary>
public sealed class AppConfigurationValidator : FdwConfigurationValidator<AppImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppConfigurationValidator"/> class.</summary>
    public AppConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required");
        RuleFor(x => x.DisplayName).NotEmpty().WithMessage("DisplayName is required");
        RuleFor(x => x.Slug).NotEmpty().WithMessage("Slug is required");
        RuleFor(x => x.Slug).Matches(@"\A[a-z0-9]+(-[a-z0-9]+)*\z")
            .When(x => !string.IsNullOrEmpty(x.Slug))
            .WithMessage("The slug '{PropertyValue}' is not lower-case words of letters and digits joined by hyphens, such as data-portal");

        RuleFor(x => x.Services).NotEmpty().WithMessage("An app states at least one service");
        RuleFor(x => x.Services)
            .Must(services => services.DistinctBy(service => service.ServiceName, StringComparer.Ordinal).Count() == services.Count)
            .WithMessage("An app states each service once");
        RuleFor(x => x.Services)
            .Must(services => services.DistinctBy(service => service.Ordinal).Count() == services.Count)
            .WithMessage("Two services of an app cannot have the same place");

        RuleForEach(x => x.Services)
            .Must(service => !ReferenceEquals(AppServices.ByName(service.ServiceName), AppServices.NotFound))
            .WithMessage((_, service) => $"'{service.ServiceName}' is not a service an app can be made of");
        RuleForEach(x => x.Services)
            .Must((app, service) => AppTypes.ByName(app.Implementation).Offers(service.ServiceName))
            .When(x => !ReferenceEquals(AppTypes.ByName(x.Implementation), AppTypes.NotFound))
            .WithMessage((app, service) => $"An app of type '{app.Implementation}' does not offer the service '{service.ServiceName}'");
    }
}
