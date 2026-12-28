using System.Security.Cryptography;

namespace Tidhold.Ctl.Backups;

/// <summary>A copied file, with the size and date its source had when it was copied, and whether it is a link to the previous copy.</summary>
internal sealed record SampledFile(string Source, string Copy, long Length, DateTime LastWriteUtc, bool IsLinked);

/// <summary>
/// Keeps an even random choice of the copied files without listing them all (reservoir sampling), so that the memory of a
/// backup stays the same whatever the number of files (ADR 0050).
/// </summary>
internal sealed class FileSample(int size)
{
    private readonly List<SampledFile> _files = new(Math.Min(size, 1024));
    private long _seen;

    public IReadOnlyList<SampledFile> Files => _files;

    public void Offer(SampledFile file)
    {
        _seen++;
        if (_files.Count < size)
        {
            _files.Add(file);
            return;
        }

        // Each file seen so far has the same chance, size / seen, to be in the sample.
        var slot = _seen <= int.MaxValue ? RandomNumberGenerator.GetInt32((int)_seen) : RandomNumberGenerator.GetInt32(int.MaxValue);
        if (slot < size)
        {
            _files[slot] = file;
        }
    }
}
