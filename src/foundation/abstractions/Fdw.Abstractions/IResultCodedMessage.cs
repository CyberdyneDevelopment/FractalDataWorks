namespace Fdw.Messages;

/// <summary>
/// A message that carries a result code: its own number, whose band says what kind of outcome the message reports (FDW-5474).
/// </summary>
/// <remarks>
/// Why a derived interface and not a member of <see cref="IGenericMessage"/>: <see cref="IGenericMessage"/> has other implementers,
/// and a new member would break each of them. A reader asks <c>message is IResultCodedMessage</c>, as it asks for
/// <see cref="IClientMessage"/>.
/// <para>
/// The result code IS the number of the message (FDW-5688): for a message a <c>[MessageLogging]</c> method
/// returns it is the method's EventId, the number in the <see cref="IGenericMessage.Code"/> text ("PREFIX-EventId"), carried here as
/// a value so a reader need not parse the text. Several messages may carry the same number. Why <see cref="ResultCode"/> and not
/// <c>Id</c>: <c>GenericMessage.Id</c> is the message's identity as a collection option.
/// </para>
/// </remarks>
public interface IResultCodedMessage : IGenericMessage
{
    /// <summary>
    /// Gets the message's result code, whose number divided by 10000 is its category.
    /// </summary>
    /// <value>The message's number; <see langword="null"/> when the message has none, as a hand-built message or a generated one whose EventId was not stated. No number is made up for it.</value>
    int? ResultCode { get; }
}
