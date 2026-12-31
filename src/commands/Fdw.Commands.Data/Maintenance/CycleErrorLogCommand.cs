using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data;

/// <summary>Closes the database server's error log and starts a new one (FDW-10372).</summary>
[TypeOption(typeof(MaintenanceCommands), "CycleErrorLog", RestrictToCurrentCompilation = true)]
public sealed class CycleErrorLogCommand : MaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="CycleErrorLogCommand"/> class.</summary>
    /// <param name="procedure">
    /// The procedure of the database that does it, for a login the server does not let do it directly; null runs the server's own command.
    /// </param>
    /// <param name="timeout">The longest it may run; null leaves it to the connection.</param>
    public CycleErrorLogCommand(MaintainedObject? procedure, MaintenanceTimeout? timeout)
        : base("CycleErrorLog", timeout)
    {
        Procedure = procedure;
    }

    /// <summary>Gets the procedure of the database that does it; null runs the server's own command.</summary>
    public MaintainedObject? Procedure { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override IGenericMessage? FirstProblem()
    {
        var incomplete = Procedure is null ? null : ObjectProblem(Procedure, "procedure");
        return incomplete is null ? base.FirstProblem() : incomplete;
    }
}
