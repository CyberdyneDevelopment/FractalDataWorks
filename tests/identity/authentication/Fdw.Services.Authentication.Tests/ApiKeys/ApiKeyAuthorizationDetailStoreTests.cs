using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.ApiKeys;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.ApiKeys;

/// <summary>
/// FDW-9649: an API key's authorization details are kept in <c>auth.ApiKeyAuthorizationDetails</c> through the Auth configuration gateway, one row per
/// key given any, and read back as they were given. A key given none has no row and reads none; a row that no longer reads is this host's failure.
/// </summary>
public sealed class ApiKeyAuthorizationDetailStoreTests
{
    private const string Tenant = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";

    private readonly Guid _keyId = Guid.CreateVersion7();
    private readonly List<ApiKeyAuthorizationDetailsEntry> _rows = [];
    private readonly List<DataStoreTarget> _targets = [];
    private readonly Mock<IConfigurationGateway> _gateway = new(MockBehavior.Loose);
    private Result<int>? _writeAnswer;
    private Result<IEnumerable<ApiKeyAuthorizationDetailsEntry>>? _readAnswer;

    private ApiKeyAuthorizationDetailStore Store()
    {
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget target, CancellationToken _) =>
            {
                _targets.Add(target);
                if (_writeAnswer is { } written) return written;
                _rows.AddRange(((InsertCommand<ApiKeyAuthorizationDetailsEntry>)command).Data);
                return Result<int>.Succeeded(1);
            });
        _gateway
            .Setup(g => g.Execute<IEnumerable<ApiKeyAuthorizationDetailsEntry>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand _, DataStoreTarget target, CancellationToken _) =>
            {
                _targets.Add(target);
                if (_readAnswer is { } answer) return answer;
                return Result<IEnumerable<ApiKeyAuthorizationDetailsEntry>>.Succeeded([.. _rows.Where(row => row.KeyId == _keyId)]);
            });

        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Loose);
        gateways.Setup(p => p.Get(AuthConnection.Name)).Returns(Result<IConfigurationGateway>.Succeeded(_gateway.Object));

        return new ApiKeyAuthorizationDetailStore(
            gateways.Object,
            new Mock<IAuthenticationContextAccessor>().SetupProperty(accessor => accessor.Current).Object,
            NullLogger<ApiKeyAuthorizationDetailStore>.Instance);
    }

    private static AuthorizationDetail TenantDetail() => new("tenant", [], [], [], [Tenant], []);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DetailsStoredAreReadBackAsTheyWereGiven()
    {
        var store = Store();

        (await store.Store(_keyId, [TenantDetail()], TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        var read = await store.Read(_keyId, TestContext.Current.CancellationToken);

        _rows.ShouldHaveSingleItem().AuthorizationDetails.ShouldBe($$"""[{"type":"tenant","identifiers":["{{Tenant}}"]}]""");
        read.ShouldHaveSucceeded()!.ShouldHaveSingleItem().Identifiers.ShouldBe([Tenant]);
        _targets.ShouldAllBe(target => target.Path == "auth" && target.Container == "ApiKeyAuthorizationDetails");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKeyGivenNoDetailsHasNoRowAndReadsNone()
    {
        var store = Store();

        (await store.Store(_keyId, [], TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        var read = await store.Read(_keyId, TestContext.Current.CancellationToken);

        _rows.ShouldBeEmpty();
        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded()!.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AWriteThatFailsIsPassedOnWithTheStoresMessage()
    {
        var store = Store();
        _writeAnswer = Failure.From(new GenericMessage("the database did not answer"));

        var stored = await store.Store(_keyId, [TenantDetail()], TestContext.Current.CancellationToken);

        stored.IsFailure.ShouldBeTrue();
        stored.Messages.Select(message => message.Message).ShouldContain(message => message.Contains("could not be stored", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARowThatNoLongerReadsIsTheHostsFailure()
    {
        var store = Store();
        _rows.Add(new ApiKeyAuthorizationDetailsEntry { KeyId = _keyId, AuthorizationDetails = """[{"type":"payment_initiation"}]""" });

        var read = await store.Read(_keyId, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CodeChain.ShouldContain(AuthenticationResultCodes.ByName("AuthorizationDetailsUnreadable"));
        var (status, problem) = ResultHttpStatusMapper.Map(read, new DefaultHttpContext());
        status.ShouldBe(500);
        problem.Detail.ShouldBe("The authorization details held for this sign-in could not be read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFailsIsAFailureNotAKeyWithNoDetails()
    {
        var store = Store();
        _readAnswer = Failure.From(new GenericMessage("the database did not answer"));

        var read = await store.Read(_keyId, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.Select(message => message.Message).ShouldContain(message => message.Contains("could not be read", StringComparison.Ordinal));
    }
}
