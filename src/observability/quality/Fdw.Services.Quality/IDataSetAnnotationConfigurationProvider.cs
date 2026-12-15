using Fdw.Services.Quality.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Quality;

/// <summary>Supplies the configured DataSetAnnotation members.</summary>
public interface IDataSetAnnotationConfigurationProvider
    
    : IDomainConfigurationProvider<IDataSetAnnotationImplementationConfiguration>,
      IDomainMemberPageProvider<IDataSetAnnotationImplementationConfiguration>
{
}
