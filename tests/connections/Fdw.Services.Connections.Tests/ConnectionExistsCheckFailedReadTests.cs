using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-7144: the create and delete existence checks pass a failed read up with its own failure. A delete is not answered 404, and a create does not
/// go ahead as though the name were free. A read that finds nothing keeps its answer.
/// </summary>
public sealed class ConnectionExistsCheckFailedReadTests
{
    private sealed class CreateProbe(IConnectionConfigurationProvider provider)
        : CreateConnectionEndpointBase(NullLogger<CreateConnectionEndpointBase>.Instance, provider)
    {
        public Task<IGenericResult<bool>> Exists(string name, CancellationToken ct) => CheckExists(new CreateConnectionRequest { Name = name }, ct);
    }

    private sealed class DeleteProbe(IConnectionConfigurationProvider provider)
        : DeleteConnectionEndpointBase(provider, new Mock<IConnectionProvider>(MockBehavior.Strict).Object, NullLogger<DeleteConnectionEndpointBase>.Instance)
    {
        public Task<IGenericResult<bool>> Exists(string name, CancellationToken ct) => CheckExistsForDelete(new ConnectionNameRequest { Name = name }, ct);
    }

    private static IConnectionConfigurationProvider Reading(IGenericResult<IConnectionImplementationConfiguration> answer)
    {
        var provider = new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("files", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return provider.Object;
    }

    private static IGenericResult<IConnectionImplementationConfiguration> Failed() =>
        GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("the store is down"));

    [Fact]
    public async Task CreatingWithAFailedExistenceReadPassesTheFailureUpAndDoesNotReadTheNameAsFree()
    {
        var exists = await new CreateProbe(Reading(Failed())).Exists("files", TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task DeletingWithAFailedExistenceReadPassesTheFailureUpAndDoesNotAnswerNotFound()
    {
        var exists = await new DeleteProbe(Reading(Failed())).Exists("files", TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ANameNothingHoldsIsFree()
    {
        var exists = await new CreateProbe(Reading(GenericResult<IConnectionImplementationConfiguration>.Success(null!))).Exists("files", TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeFalse();
    }
}
