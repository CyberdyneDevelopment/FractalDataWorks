using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fdw.Claims.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>Registers the kind this project's pre-processor tests declare, once per test process.</summary>
/// <remarks>
/// The registration generator emits the cross-assembly RegisterMember calls for every assembly this one references, and never for the
/// assembly it runs in (FDW-3541), so <see cref="AuthorizationTargetPreProcessorTests.HoldersKind"/> is not in
/// <see cref="AuthorizationTargetKinds"/> unless this assembly puts it there: without it the lookup answers the NotFound placeholder.
/// The collection freezes on its first read; a module initializer runs when this assembly loads, before any test can read it.
/// </remarks>
[ExcludeFromCodeCoverage]
internal static class AuthorizationTargetKindRegistration
{
    [ModuleInitializer]
    internal static void Register() => AuthorizationTargetKinds.RegisterMember(new AuthorizationTargetPreProcessorTests.HoldersKind());
}
