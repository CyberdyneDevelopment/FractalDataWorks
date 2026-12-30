using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>What an attach or a detach acts on (FDW-3948): the kind of subject whose link table is written, the gateway onto the store, and the evaluation.</summary>
/// <param name="Kind">The kind of subject.</param>
/// <param name="Gateway">The gateway onto the configuration store.</param>
/// <param name="Evaluation">The evaluation, of the kind the subject is.</param>
internal sealed record EvaluationLinkTarget(IEvaluationSubjectKind Kind, IConfigurationGateway Gateway, IEvaluationImplementationConfiguration Evaluation);
