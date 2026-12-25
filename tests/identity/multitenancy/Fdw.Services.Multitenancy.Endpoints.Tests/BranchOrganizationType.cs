using Fdw.Collections;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>An organization type that a package other than the framework's brings.</summary>
[Implementation(typeof(OrganizationTypes), "Branch")]
public sealed class BranchOrganizationType : OrganizationType
{
    public BranchOrganizationType()
        : base("Branch", "Branch", "A branch office.", "BranchOrganizationConfiguration")
    {
    }

    public override IOrganizationImplementationConfiguration NewRecord() => new OrganizationImplementationConfiguration();
}
