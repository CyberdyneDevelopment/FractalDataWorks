namespace Fdw.Web.Http.Authentication;

using System;
using Fdw.Results;
using Fdw.Services.Outbound;

/// <summary>
/// The host did not send a request, because the token for it could not be obtained (FDW-10743).
/// </summary>
public sealed class AccessTokenNotObtainedException : RequestNotSentException
{
    /// <summary>Initializes a new instance of the <see cref="AccessTokenNotObtainedException"/> class.</summary>
    /// <param name="refusal">The failure or the cancel of the token provider.</param>
    public AccessTokenNotObtainedException(Result refusal)
        : base(refusal)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AccessTokenNotObtainedException"/> class.</summary>
    /// <param name="message">The message.</param>
    public AccessTokenNotObtainedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AccessTokenNotObtainedException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public AccessTokenNotObtainedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AccessTokenNotObtainedException"/> class.</summary>
    public AccessTokenNotObtainedException()
    {
    }
}
