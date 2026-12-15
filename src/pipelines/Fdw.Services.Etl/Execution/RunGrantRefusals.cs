using System;
using Fdw.Messages;

namespace Fdw.Services.Etl.Execution;

/// <summary>The refusals a caller of <see cref="RunGrantJudgment"/> logs and returns, each naming what the caller judges the grant for.</summary>
/// <param name="NotRead">A grant that is not there or could not be read; given the grant service's own message.</param>
/// <param name="Ended">A grant that has ended or was revoked; given how it ended.</param>
/// <param name="NotCovering">A grant that does not allow every permission the run's roles carry; given the permissions it does not allow.</param>
internal sealed record RunGrantRefusals(Func<string?, IGenericMessage> NotRead, Func<string, IGenericMessage> Ended, Func<string, IGenericMessage> NotCovering);
