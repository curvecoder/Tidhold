namespace Tidhold.Server.Files;

/// <summary>Counts the searches each user runs. Each one reads a whole home, so many at once would keep the disk busy for everybody.</summary>
internal sealed class SearchSlots
{
    private readonly UploadSlots _slots = new();

    /// <summary>Takes a slot for <paramref name="userId"/>, or null when the user already runs <paramref name="maximum"/> searches.</summary>
    public IDisposable? TryTake(Guid userId, int maximum) => _slots.TryTake(userId, maximum);
}
