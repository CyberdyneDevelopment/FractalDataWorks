using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>
/// Base class of the soft-delete modes: the ways a soft delete picks the rows it flags.
/// </summary>
public abstract class SoftDeleteModeBase : TypeOptionBase<SoftDeleteModeBase>, ISoftDeleteMode
{
    /// <summary>
    /// Initializes the NotFound sentinel.
    /// </summary>
    protected SoftDeleteModeBase()
        : base(0, "NotFound")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftDeleteModeBase"/> class.
    /// </summary>
    /// <param name="name">The name of this mode.</param>
    /// <param name="description">The description of this mode.</param>
    /// <param name="requiresMarker">Whether this mode selects rows by a marker column and value.</param>
    /// <param name="seeksRows">Whether a connection finds the rows this mode flags by an index seek on the filter's key, never a scan.</param>
    protected SoftDeleteModeBase(string name, string description, bool requiresMarker, bool seeksRows)
        : base(name, $"Commands:Data:SoftDelete:{name}", $"{name} soft delete", description, "SoftDelete")
    {
        RequiresMarker = requiresMarker;
        SeeksRows = seeksRows;
    }

    /// <inheritdoc />
    public bool RequiresMarker { get; }

    /// <inheritdoc />
    public bool SeeksRows { get; }

    /// <inheritdoc />
    public virtual bool NeedsSourceSet => false;

    /// <inheritdoc />
    public virtual IGenericMessage? Problem(SoftDeleteOptions options) => Problem($"'{Name}' is not a soft-delete mode");

    /// <inheritdoc />
    public virtual IReadOnlyList<SoftDeleteMarker> Conditions(SoftDeleteOptions options) => [];

    /// <summary>Answers <paramref name="reason"/> as the soft-delete options' problem message.</summary>
    /// <param name="reason">What is wrong, in words.</param>
    /// <returns>The message.</returns>
    protected static IGenericMessage Problem(string reason)
        => CommandOptionsLog.SoftDeleteOptionsInconsistent(NullLogger.Instance, reason);
}
