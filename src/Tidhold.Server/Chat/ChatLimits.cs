namespace Tidhold.Server.Chat;

/// <summary>Column sizes of the chat tables: the settings below them can only be lowered.</summary>
internal static class ChatLimits
{
    public const int TitleMaximumLength = 200;

    public const int StoredTextMaximumLength = 20_000;
}
