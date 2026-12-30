using System.Text.Json;
using Fdw.Collections;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A kind of Cucumber Messages envelope the reader joins on (FDW-9685): each files its message where the join reads it.</summary>
public interface IMessageKind : ITypeOption<int, MessageKindBase>
{
    /// <summary>Gets the envelope property a message of this kind is written under (testStepFinished).</summary>
    string Wording { get; }

    /// <summary>Files a message of this kind in the file's index. A message that lacks what the join reads it by is passed over.</summary>
    /// <param name="file">The file being read.</param>
    /// <param name="message">The message.</param>
    void Take(CucumberFile file, JsonElement message);
}
