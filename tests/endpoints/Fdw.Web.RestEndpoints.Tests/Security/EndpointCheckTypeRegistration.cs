using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fdw.Web.RestEndpoints.Security;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>Registers the host check this project's endpoint check tests declare, once per test process.</summary>
/// <remarks>
/// The registration generator emits the cross-assembly RegisterMember calls for every assembly this one references, and never for the
/// assembly it runs in (FDW-3541), so <see cref="EndpointCheckTypesTests.HostCheck"/> is not in <see cref="EndpointCheckTypes"/> unless this
/// assembly puts it there, as a host's entry assembly does for the checks of the assemblies it references. The collection freezes on its first
/// read; a module initializer runs when this assembly loads, before any test can read it.
/// </remarks>
[ExcludeFromCodeCoverage]
internal static class EndpointCheckTypeRegistration
{
    [ModuleInitializer]
    internal static void Register() => EndpointCheckTypes.RegisterMember(new EndpointCheckTypesTests.HostCheck());
}
