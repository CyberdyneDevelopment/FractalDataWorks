using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fdw.Claims.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>Registers the detail type this project's pre-processor tests declare, once per test process (see <see cref="AuthorizationTargetKindRegistration"/>).</summary>
[ExcludeFromCodeCoverage]
internal static class AuthorizationDetailTypeRegistration
{
    [ModuleInitializer]
    internal static void Register() => AuthorizationDetailTypes.RegisterMember(new ProjectAuthorizationDetailType());
}
