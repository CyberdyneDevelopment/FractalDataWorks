using System;

namespace Fdw.Services.Authentication.Abstractions.SignIns;

/// <summary>One sign-in, as the log of sign-ins records it (FDW-2729, FDW-9639), taken when the sign-in was made.</summary>
/// <param name="UserId">The person.</param>
/// <param name="ServiceName">The Session authentication service the sign-in was issued into; null when the flow issued a bearer token or a key was presented.</param>
/// <param name="FlowName">The flow that authenticated the person, or the kind of key presented.</param>
/// <param name="At">When the person signed in.</param>
/// <param name="Caller">Who was calling, read from the request in hand at the call (<see cref="ISignInLog.Caller"/>).</param>
public sealed record SignInEntry(Guid UserId, string? ServiceName, string FlowName, DateTimeOffset At, SignInCaller Caller);
