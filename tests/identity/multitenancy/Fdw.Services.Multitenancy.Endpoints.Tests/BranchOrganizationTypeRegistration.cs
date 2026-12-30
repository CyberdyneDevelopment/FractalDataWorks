using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fdw.Services.Organizations;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>Registers <see cref="BranchOrganizationType"/> before any test runs, as a host's generated start registers the types of the packages it references.</summary>
internal static class BranchOrganizationTypeRegistration
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The ModuleInitializer attribute should not be used in libraries", Justification = "The type is registered before the collection is first read.")]
    internal static void Register() => OrganizationTypes.RegisterMember(new BranchOrganizationType());
}
