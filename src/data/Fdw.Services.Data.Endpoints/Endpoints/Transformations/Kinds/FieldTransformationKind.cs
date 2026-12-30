using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Conventions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The Field kind: one operation applied to one field's value, with the parameter values that operation declares. It takes
/// <c>transformationType</c> and <c>parameters</c>, and refuses the members of the Built kind.
/// </summary>
[TypeOption(typeof(TransformationKinds), "Field", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class FieldTransformationKind : TransformationKindBase
{
    /// <summary>Initializes a new instance of the <see cref="FieldTransformationKind"/> class.</summary>
    public FieldTransformationKind() : base("Field")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21540, 21542)]
    [ReturnsResultCodeRange(21562, 21563)]
    public override Task<Result<ITransformationImplementationConfiguration>> Prepare(
        CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(Prepared(request, context));

    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21540, 21542)]
    [ReturnsResultCodeRange(21562, 21563)]
    private Result<ITransformationImplementationConfiguration> Prepared(CreateTransformationRequest request, TransformationKindContext context)
    {
        if (request.Inputs is not null)
        {
            return Refused(TransformationKindLog<TransformationKindContext>.MemberNotForKind(context.Logger, Name, "inputs"));
        }

        if (request.Results is not null)
        {
            return Refused(TransformationKindLog<TransformationKindContext>.MemberNotForKind(context.Logger, Name, "results"));
        }

        if (string.IsNullOrWhiteSpace(request.TransformationType))
        {
            return Refused(TransformationKindLog<TransformationKindContext>.MemberRequired(context.Logger, Name, "transformationType"));
        }

        var valid = TransformationEndpointSupport.Validate(request.TransformationType, request.Parameters, context.Logger);
        return !valid.IsSuccess
            ? valid.PassUp<ITransformationImplementationConfiguration>()
            : Result<ITransformationImplementationConfiguration>.Succeeded(new FieldTransformationConfiguration
            {
                Description = request.Description,
                TransformationType = request.TransformationType,
                IsSystemProvided = false,
                Parameters = [.. request.Parameters.Select(p => new FieldTransformationParameterConfiguration { Name = p.Name, Value = p.Value })],
            });
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21545, 21562, 91010)]
    [ReturnsResultCodeRange(21540, 21542)]
    public override Task<Result<ITransformationImplementationConfiguration>> PrepareUpdate(
        UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(PreparedUpdate(request, existing, context));

    [ApprovedFallback("an update that omits a field keeps the stored value")]
    [ReturnsResultCodes(21545, 21562, 91010)]
    [ReturnsResultCodeRange(21540, 21542)]
    private Result<ITransformationImplementationConfiguration> PreparedUpdate(
        UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context)
    {
        if (request.Inputs is not null || request.Results is not null)
        {
            return Refused(TransformationKindLog<TransformationKindContext>.MemberNotForKind(context.Logger, Name, request.Inputs is not null ? "inputs" : "results"));
        }

        if (existing is not IFieldTransformationConfiguration field)
        {
            return Refused(FieldMappingTransformationEndpointLog<TransformationKindContext>.TransformationNotFieldLevel(context.Logger, existing.Name, existing.Implementation));
        }

        var type = request.TransformationType ?? field.TransformationType;
        var parameters = request.Parameters
            ?? [.. field.Parameters.Select(p => new TransformationParameterPayload { Name = p.Name, Value = p.Value })];
        var valid = TransformationEndpointSupport.Validate(type, parameters, context.Logger);
        return !valid.IsSuccess
            ? valid.PassUp<ITransformationImplementationConfiguration>()
            : Result<ITransformationImplementationConfiguration>.Succeeded(new FieldTransformationConfiguration
            {
                // A new instance rather than the stored one: that one may be the provider's cached copy.
                Id = field.Id,
                Description = request.Description ?? field.Description,
                TransformationType = type,
                IsSystemProvided = false,
                Parameters = [.. parameters.Select(p => new FieldTransformationParameterConfiguration { Name = p.Name, Value = p.Value })],
            });
    }

    /// <inheritdoc />
    public override void Describe(ITransformationImplementationConfiguration transformation, TransformationPayload payload)
    {
        if (transformation is not IFieldTransformationConfiguration field)
        {
            return;
        }

        payload.TransformationType = field.TransformationType;
        payload.Parameters = TransformationEndpointSupport.ToParameterPayloads(field.Parameters);
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(message))]
    private static Result<ITransformationImplementationConfiguration> Refused(IGenericMessage message) =>
        Failure.From(message);
}
