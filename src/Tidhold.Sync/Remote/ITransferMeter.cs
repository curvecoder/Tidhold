namespace Tidhold.Sync.Remote;

/// <summary>Counts the bytes of the file under way.</summary>
internal interface ITransferMeter
{
    /// <summary>Bytes that just went one way or the other.</summary>
    void Add(long bytes);

    /// <summary>Bytes the server already had, from an upload that was cut.</summary>
    void Skip(long bytes);
}
