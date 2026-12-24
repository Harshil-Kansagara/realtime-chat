using RealtimeChat.Domain;

namespace RealtimeChat.UnitTests;

public class DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("a name that is much longer than thirty characters")]
    public void Guest_needs_a_short_name(string? name) =>
        Assert.Throws<ChatRuleException>(() => Guest.Create(name, [], Now));

    [Fact]
    public void Guest_interests_are_normalized()
    {
        var guest = Guest.Create(" Asha ", [" Music", "music", "", "CHESS"], Now);

        Assert.Equal("Asha", guest.DisplayName);
        Assert.Equal(["music", "chess"], guest.Interests);
    }

    [Fact]
    public void Guest_can_have_five_interests() =>
        Assert.Throws<ChatRuleException>(() => Guest.Create("Asha", ["a", "b", "c", "d", "e", "f"], Now));

    [Fact]
    public void Room_needs_two_different_guests()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Room.Start(id, id, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public void Message_cannot_be_blank(string text) =>
        Assert.Throws<ChatRuleException>(() => Message.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), text, Now));

    [Fact]
    public void Message_has_a_length_limit()
    {
        Message Create(int length) =>
            Message.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('x', length), Now);

        Assert.Equal(Message.MaxLength, Create(Message.MaxLength).Text.Length);
        Assert.Throws<ChatRuleException>(() => Create(Message.MaxLength + 1));
    }
}
