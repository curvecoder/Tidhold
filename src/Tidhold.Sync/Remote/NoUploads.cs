namespace Tidhold.Sync.Remote;

/// <summary>For a connection that only asks: no upload is ever under way.</summary>
internal sealed class NoUploads : IPendingUploads
{
    public (Guid Id, string Stamp)? Find(string path) => null;

    public IReadOnlyCollection<string> ReadPaths() => [];

    public void Remember(string path, Guid id, string stamp) => throw new InvalidOperationException("This connection sends no file.");

    public void Forget(string path)
    {
        // There is nothing to forget.
    }
}
