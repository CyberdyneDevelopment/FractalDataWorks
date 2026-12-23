using System.Text.Json;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>Base for the kinds of Cucumber Messages envelope the reader joins on.</summary>
public abstract class MessageKindBase : TypeOptionBase<MessageKindBase>, IMessageKind
{
    /// <summary>Initializes a new instance of the <see cref="MessageKindBase"/> class.</summary>
    /// <param name="name">The kind's name in the collection.</param>
    /// <param name="wording">The envelope property a message of this kind is written under.</param>
    protected MessageKindBase(string name, string wording)
        : base(name)
    {
        Wording = wording;
    }

    /// <inheritdoc />
    [TypeLookup("ByWording")]
    public string Wording { get; }

    /// <inheritdoc />
    public abstract void Take(CucumberFile file, JsonElement message);
}
