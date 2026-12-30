using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Tests;

/// <summary>
/// The refusal 20458 is written for the caller (r854-rst): it names the kind asked for and lists the kinds there are. A code that does not say so answers
/// with its category's generic text, which is what the document record routes did until the code stated it.
/// </summary>
public sealed class DocumentDefinitionKindUnknownCodeTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheCallerIsToldWhichKindWasAskedForAndWhichThereAre()
    {
        var message = DocumentRecordResultCodes.ByName("DocumentDefinitionKindUnknown")
            .FormatClientMessage(ResultDetails.Create("Kind", "Colour", "Kinds", "Workflow, ReminderRule"));

        message.ShouldNotBeNull();
        message.ShouldContain("Colour");
        message.ShouldContain("Workflow, ReminderRule");
    }
}
