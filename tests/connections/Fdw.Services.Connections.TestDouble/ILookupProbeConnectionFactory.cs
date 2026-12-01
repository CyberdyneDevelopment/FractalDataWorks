using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>Factory contract for <see cref="LookupProbeConnectionConfiguration"/>; nothing opens a connection through it.</summary>
public interface ILookupProbeConnectionFactory : IConnectionFactory<IGenericConnection, LookupProbeConnectionConfiguration>
{
}
