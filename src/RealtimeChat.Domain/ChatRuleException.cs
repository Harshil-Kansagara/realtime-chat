namespace RealtimeChat.Domain;

/// <summary>A request broke a chat rule. The message is safe to show to the user.</summary>
public sealed class ChatRuleException(string message) : Exception(message);
