using System;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// The messaging limits a host gets when it changes none and states none (FDW-7058, FDW-7059, FDW-7103): the option's declared defaults, resolved the way
/// registration resolves them, so a test never writes the number itself.
/// </summary>
internal static class MessagingDefaults
{
    /// <summary>The default of one limit, by its key.</summary>
    /// <param name="field">The limit's key, such as <c>MaxPictureBytes</c>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="InvalidOperationException">The default did not resolve; the message gives the field and the refusal (FDW-9522).</exception>
    public static int Of(string field)
    {
        var declared = DeclaredSetting.Count(new DefaultMessagingServiceType(), field, NullLogger<DefaultMessagingServiceType>.Instance);
        return declared.IsSuccess
            ? declared.ShouldHaveSucceeded()
            : throw new InvalidOperationException(string.Concat("The messaging default ", field, " did not resolve: ", declared.CurrentMessage));
    }
}
