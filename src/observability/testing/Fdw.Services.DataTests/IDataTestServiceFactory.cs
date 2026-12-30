using Fdw.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Services.DataTests;

/// <summary>The factory contract of the data test service types.</summary>
public interface IDataTestServiceFactory : IServiceFactory<IGenericService, IServiceConfiguration>
{
}
