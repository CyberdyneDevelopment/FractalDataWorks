using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>
/// The kinds of Cucumber Messages envelope the reader joins a scenario's results on (FDW-9685), found by the envelope property each is written
/// under. A kind not here (source, stepDefinition, testStepStarted...) is passed over.
/// </summary>
[TypeCollection(typeof(MessageKindBase), typeof(IMessageKind), typeof(CucumberMessageKinds))]
[ExcludeFromCodeCoverage]
public abstract partial class CucumberMessageKinds : TypeCollectionBase<MessageKindBase, IMessageKind>
{
}
