using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Authorization.Configuration;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-7125: a cancel at the gateway reaches the caller of <see cref="TenantOrgAccessConfigurationProvider"/> as cancelled, never as
/// ReadFailed or WriteFailed, and a cancelled step is never counted as written. The gateway stand-in is strict.
/// </summary>
public sealed class TenantOrgAccessConfigurationProviderCancelTests
{
    private static readonly Guid User = new("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Org = new("44444444-0000-0000-0000-000000000001");

    private static TenantOrgAccessConfigurationProvider Provider(Mock<IConfigurationGateway> gateway)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new TenantOrgAccessConfigurationProvider(gateways.Object, NullLogger<TenantOrgAccessConfigurationProvider>.Instance);
    }

    // Each call the provider makes takes the next answer, in order: the removal first, then one insert per permission.
    private static void Answers(Mock<IConfigurationGateway> gateway, params Result<int>[] answers)
    {
        var sequence = gateway.SetupSequence(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()));
        foreach (var answer in answers)
        {
            sequence = sequence.ReturnsAsync(answer);
        }
    }

    private static void Executed(Mock<IConfigurationGateway> gateway, int times)
        => gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Exactly(times));

    private static Result<int> CancelledCount() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>();

    [Fact]
    public async Task ACancelledReadOfTheMembersPassesUpAsCancelled()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<TenantOrgAccessConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<TenantOrgAccessConfiguration>>());

        var members = await Provider(gateway).Members(Tenant, Org, TestContext.Current.CancellationToken);

        members.IsFailure.ShouldBeFalse();
        members.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledRemovalWhenClearingPassesUpAsCancelled()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        Answers(gateway, CancelledCount());

        var cleared = await Provider(gateway).Clear(User, Tenant, Org, TestContext.Current.CancellationToken);

        cleared.IsFailure.ShouldBeFalse();
        cleared.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledRemovalWhenReplacingPassesUpAsCancelledAndNoRowIsWritten()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        Answers(gateway, CancelledCount());

        var replaced = await Provider(gateway).Replace(User, Tenant, Org, "Administrator", ["organizations:read", "organizations:write"], TestContext.Current.CancellationToken);

        replaced.IsFailure.ShouldBeFalse();
        replaced.ResultCode().ShouldBe(CancelledResult.ResultCode);
        Executed(gateway, 1);
    }

    [Fact]
    public async Task ACancelledInsertWhenReplacingPassesUpAsCancelledAndNoFurtherRowIsWritten()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        Answers(gateway, Result<int>.Succeeded(1), CancelledCount());

        var replaced = await Provider(gateway).Replace(User, Tenant, Org, "Administrator", ["organizations:read", "organizations:write"], TestContext.Current.CancellationToken);

        replaced.IsFailure.ShouldBeFalse();
        replaced.ResultCode().ShouldBe(CancelledResult.ResultCode);
        Executed(gateway, 2);
    }
}
