using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data;

/// <summary>Backs up the transaction log of the database (FDW-10372).</summary>
[TypeOption(typeof(MaintenanceCommands), "BackUpLog", RestrictToCurrentCompilation = true)]
public sealed class BackUpLogCommand : MaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="BackUpLogCommand"/> class.</summary>
    /// <param name="destination">The file the backup is written to, as the database server sees it.</param>
    /// <param name="timeout">The longest the backup may run; null leaves it to the connection.</param>
    public BackUpLogCommand(string destination, MaintenanceTimeout? timeout)
        : base("BackUpLog", timeout)
    {
        Destination = destination;
    }

    /// <summary>Gets the file the backup is written to, as the database server sees it.</summary>
    public string Destination { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override IGenericMessage? FirstProblem() =>
        string.IsNullOrWhiteSpace(Destination) ? Problem("it has no destination") : base.FirstProblem();
}
