using System;
using Microsoft.Extensions.Logging;

namespace Fdw.MessageLogging;

/// <summary>Hands a logger to another class (FDW-9710).</summary>
public static class LoggerOwnerExtensions
{
    /// <summary>
    /// The same logger as the logger of <typeparamref name="TOwner"/>, for a class that logs through its own Log class with a logger another class gives it.
    /// </summary>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="logger">The logger.</param>
    /// <returns><paramref name="logger"/> itself when it already has that owner, otherwise a logger that writes to it.</returns>
    /// <remarks>
    /// Why not <c>ILoggerFactory.CreateLogger&lt;TOwner&gt;()</c>: that gives the lines another category. Here a line keeps the category of the logger it
    /// is written to, so a filter by category still finds it.
    /// </remarks>
    public static ILogger<TOwner> ForOwner<TOwner>(this ILogger logger) => logger switch
    {
        null => throw new ArgumentNullException(nameof(logger)),
        ILogger<TOwner> owned => owned,
        _ => new OwnedLogger<TOwner>(logger),
    };
}
