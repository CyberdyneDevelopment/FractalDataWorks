using System.Threading;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>One call of the shared run code that <see cref="HeldRunCode"/> recorded: the request, its refusal, the run's handle and the token it ran under.</summary>
internal sealed record HeldRunCall(PipelineExecutionRequest Request, PipelineRunRefusal? Refusal, PipelineRunHandle Run, CancellationToken StoppingToken);
