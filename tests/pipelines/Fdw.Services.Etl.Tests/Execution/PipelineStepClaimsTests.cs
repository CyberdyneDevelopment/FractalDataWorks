using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>Tests for the claim of a step that acts outside the run, when the store fails (FDW-10782).</summary>
public sealed class PipelineStepClaimsTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AClaimThatCannotBeMadeKeepsItsOwnCodeBeforeTheStores()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the write was refused", "STORE-71001")));
        gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineStepClaimRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "STORE-71000")));
        var gateways = new Mock<IDataGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.ByName(DataGatewayNames.HostServices)).Returns(gateway.Object);

        var claimed = await new PipelineStepClaims(gateways.Object, new StatedPipelineRuns("OpsDb"), RunReach.System())
            .Claim(Guid.NewGuid(), Guid.NewGuid(), "send", 1, Guid.NewGuid(), TestContext.Current.CancellationToken);

        claimed.IsFailure.ShouldBeTrue();
        claimed.Messages.Select(message => message.Code).ShouldBe(["PIPESTEPCLAIM-70923", "STORE-71000"]);
        claimed.Messages[0].Message.ShouldContain("the write was refused");
    }
}
