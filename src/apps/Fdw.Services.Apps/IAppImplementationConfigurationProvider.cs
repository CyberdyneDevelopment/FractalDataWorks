using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;

namespace Fdw.Services.Apps;

/// <summary>Reads and writes the implementation rows of apps.</summary>
public interface IAppImplementationConfigurationProvider : IImplementationConfigurationProvider<IAppImplementationConfiguration>
{
}
