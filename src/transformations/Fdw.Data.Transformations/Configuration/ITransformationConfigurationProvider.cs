using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Data.Transformations.Configuration;

/// <summary>Supplies the configured transformations.</summary>
public interface ITransformationConfigurationProvider
    : IDomainConfigurationProvider<ITransformationImplementationConfiguration>,
      IDomainMemberPageProvider<ITransformationImplementationConfiguration>
{
}
