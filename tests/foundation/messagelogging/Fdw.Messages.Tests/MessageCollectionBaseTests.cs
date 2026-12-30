using System;
using System.Collections.Immutable;
using Shouldly;
using Xunit;

namespace Fdw.Messages.Tests;

/// <summary>
/// A message collection refuses a second message under one id or name, and guesses no empty entry (FDW-3478).
/// </summary>
public class MessageCollectionBaseTests
{
    // The collection's statics are per message type, so each test has its own.
    private abstract class NumberedMessage : MessageTemplate<MessageSeverity>
    {
        protected NumberedMessage(int id, string name)
            : base(id, name, MessageSeverity.Information, "text", null, null)
        {
        }
    }

    private sealed class SameIdMessage(int id, string name) : NumberedMessage(id, name);

    private sealed class SameNameMessage(int id, string name) : NumberedMessage(id, name);

    private sealed class NoEmptyMessage(int id, string name) : NumberedMessage(id, name);

    private sealed class WithEmptyMessage(int id, string name) : NumberedMessage(id, name);

    private sealed class Collection<T> : MessageCollectionBase<T>
        where T : NumberedMessage
    {
        public static void Load(params T[] values) => Initialize(ImmutableArray.Create(values));
    }

    [Fact]
    public void ASecondMessageUnderOneIdIsRefused()
    {
        var refused = Should.Throw<InvalidOperationException>(
            () => Collection<SameIdMessage>.Load(new SameIdMessage(1, "First"), new SameIdMessage(1, "Second")));

        refused.Message.ShouldContain("First");
        refused.Message.ShouldContain("Second");
    }

    [Fact]
    public void ASecondMessageUnderOneNameIsRefused()
    {
        Should.Throw<InvalidOperationException>(
            () => Collection<SameNameMessage>.Load(new SameNameMessage(1, "Same"), new SameNameMessage(2, "same")));
    }

    [Fact]
    public void ANameThatOnlyContainsEmptyIsNotTheEmptyEntry()
    {
        Collection<NoEmptyMessage>.Load(new NoEmptyMessage(1, "BufferEmpty"));

        Should.Throw<InvalidOperationException>(() => Collection<NoEmptyMessage>.Empty());
    }

    [Fact]
    public void TheMessageNamedEmptyIsTheEmptyEntry()
    {
        var empty = new WithEmptyMessage(2, "Empty");
        Collection<WithEmptyMessage>.Load(new WithEmptyMessage(1, "BufferEmpty"), empty);

        Collection<WithEmptyMessage>.Empty().ShouldBeSameAs(empty);
    }
}
