using System;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.SystemRoleConfiguration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-9172 (h925): the system role mapping is read the first time a name is asked for, not when the singleton is resolved, so a host's container resolves with no store; a mapping
/// with no administrator role still stops the host (the first ask throws), and a failed read is not remembered.
/// </summary>
public sealed class DefaultSystemRoleConfigurationReadTests
{
    private static SystemRoleMappingConfiguration Mapping(string? admin) => new() { Name = "SystemRoleMapping", AdminRoleName = admin, OperatorRoleName = "Operator", ViewerRoleName = "Viewer" };

    [Fact]
    public void ConstructingOverAReadReadsNothing()
    {
        var reads = 0;

        _ = new DefaultSystemRoleConfiguration(() =>
        {
            reads++;
            return Mapping("Admin");
        }, NullLogger<DefaultSystemRoleConfiguration>.Instance);

        reads.ShouldBe(0);
    }

    [Fact]
    public void TheFirstAskReadsTheMappingOnceAndEveryAskAfterItIsAnsweredFromIt()
    {
        var reads = 0;
        var sut = new DefaultSystemRoleConfiguration(() =>
        {
            reads++;
            return Mapping("Admin");
        }, NullLogger<DefaultSystemRoleConfiguration>.Instance);

        sut.AdminRoleName.ShouldBe("Admin");
        sut.OperatorRoleName.ShouldBe("Operator");
        sut.IsSystemRole("viewer").ShouldBeTrue();
        sut.IsSystemRole("Clerk").ShouldBeFalse();

        reads.ShouldBe(1);
    }

    [Fact]
    public void AMappingWithNoAdministratorRoleThrowsAtTheFirstAskAndTheNextAskReadsAgain()
    {
        var reads = 0;
        var admin = (string?)null;
        var sut = new DefaultSystemRoleConfiguration(() =>
        {
            reads++;
            return Mapping(admin);
        }, NullLogger<DefaultSystemRoleConfiguration>.Instance);

        Should.Throw<InvalidOperationException>(() => sut.AdminRoleName).Message.ShouldContain("AdminRoleName is required");
        reads.ShouldBe(1);

        admin = "Admin";
        sut.AdminRoleName.ShouldBe("Admin");
        reads.ShouldBe(2);
    }

    [Fact]
    public void ConstructingOverAMappingThatIsAlreadyKnownRefusesAMissingAdministratorRoleAtOnce()
    {
        Should.Throw<InvalidOperationException>(() => new DefaultSystemRoleConfiguration(Mapping("  "), NullLogger<DefaultSystemRoleConfiguration>.Instance));
    }
}
