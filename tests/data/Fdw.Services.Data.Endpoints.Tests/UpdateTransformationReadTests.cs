using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// Tests for the read of the stored transformation in <see cref="UpdateTransformationEndpointBase"/>'s validation and update (FDW-8952): a transformation
/// that is not there answers its not-found message, and a read that failed is passed up with its own code, never answered as not found.
/// </summary>
public sealed class UpdateTransformationReadTests
{
    private const string NotFoundMessage = "No transformation named 'Trim'";

    private sealed class Probe(ITransformationConfigurationProvider transformations) : UpdateTransformationEndpointBase(
        NullLogger<UpdateTransformationEndpointBase>.Instance, transformations, new Mock<IEffectiveSettingsProvider>().Object)
    {
        public Task<Result> Validate(UpdateTransformationRequest request, TransformationPayload existing, CancellationToken cancellationToken) =>
            ValidateUpdate(request, existing, cancellationToken);

        public Task<Result<TransformationPayload>> Replace(UpdateTransformationRequest request, TransformationPayload existing, CancellationToken cancellationToken) =>
            Update(request, existing, cancellationToken);
    }

    private static Probe Reading(Result<ITransformationImplementationConfiguration> read)
    {
        var provider = new Mock<ITransformationConfigurationProvider>();
        provider.Setup(p => p.Get("Trim", It.IsAny<CancellationToken>())).ReturnsAsync(read);
        return new Probe(provider.Object);
    }

    private static Result<ITransformationImplementationConfiguration> Absent() =>
        Result<ITransformationImplementationConfiguration>.NoValue();

    private static Result<ITransformationImplementationConfiguration> Failed() =>
        Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021"));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATransformationThatIsNotThereIsRefusedAsNotFoundByTheValidationAndTheUpdate()
    {
        var request = new UpdateTransformationRequest { Name = "Trim" };
        var existing = new TransformationPayload { Name = "Trim" };
        var probe = Reading(Absent());

        var validated = await probe.Validate(request, existing, TestContext.Current.CancellationToken);
        var updated = await probe.Replace(request, existing, TestContext.Current.CancellationToken);

        validated.IsFailure.ShouldBeTrue();
        validated.CurrentMessage.ShouldBe(NotFoundMessage);
        updated.IsFailure.ShouldBeTrue();
        updated.CurrentMessage.ShouldBe(NotFoundMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATransformationWhoseReadFailsPassesTheReadsOwnCodeUpFromTheValidationAndTheUpdate()
    {
        var request = new UpdateTransformationRequest { Name = "Trim" };
        var existing = new TransformationPayload { Name = "Trim" };
        var probe = Reading(Failed());

        var validated = await probe.Validate(request, existing, TestContext.Current.CancellationToken);
        var updated = await probe.Replace(request, existing, TestContext.Current.CancellationToken);

        validated.IsFailure.ShouldBeTrue();
        validated.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        validated.CurrentMessage.ShouldNotBe(NotFoundMessage);
        updated.IsFailure.ShouldBeTrue();
        updated.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        updated.CurrentMessage.ShouldNotBe(NotFoundMessage);
    }
}
