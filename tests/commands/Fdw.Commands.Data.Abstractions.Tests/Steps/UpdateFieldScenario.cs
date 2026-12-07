using Fdw.Schema;

namespace Fdw.Commands.Data.Abstractions.Tests.Steps;

/// <summary>What one scenario of UpdateFieldSelection.feature holds between its steps: the container's fields, the record, the update and what the scope decided.</summary>
internal sealed class UpdateFieldScenario
{
    public IReadOnlyList<IField> Fields { get; set; } = [];

    public IDictionary<string, object?> Record { get; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public IDataCommand Command { get; set; } = new Mock<IDataCommand>().Object;

    public UpdateFieldChoice Choice { get; set; }
}
