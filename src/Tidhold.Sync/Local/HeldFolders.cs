using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// What each folder holds, by its path: the top is the empty one. It stays in memory for as long as the program runs, so each
/// folder is one block of bytes, with the names alone and not the paths (ADR 0074). An entry takes about 50 bytes instead of
/// 370.
/// </summary>
internal sealed class HeldFolders
{
    // Set on the kind when the name is not valid Unicode, which Windows allows: it is then kept as it is.
    private const byte RawName = 0x80;

    private readonly Dictionary<string, byte[]> _folders = new(StringComparer.Ordinal);

    /// <summary>The paths of the folders.</summary>
    public IReadOnlyCollection<string> Paths => _folders.Keys;

    /// <summary>The weight of all the entries in memory. A test limits it for each of them.</summary>
    public long Bytes => _folders.Values.Sum(block => (long)block.Length);

    public bool Contains(string folder) => _folders.ContainsKey(folder);

    /// <summary>What a folder holds, by path. Changing the result changes nothing here.</summary>
    public Dictionary<string, LocalEntry>? Read(string folder)
    {
        if (!_folders.TryGetValue(folder, out var block))
        {
            return null;
        }

        var entries = new Dictionary<string, LocalEntry>(StringComparer.Ordinal);
        var top = folder.Length == 0 ? string.Empty : folder + "/";
        for (ReadOnlySpan<byte> rest = block; !rest.IsEmpty;)
        {
            var entry = Next(ref rest);
            entries[top + NameOf(entry.Kind, entry.Name)] = EntryOf(entry.Kind, entry.Stamp);
        }

        return entries;
    }

    /// <summary>What it holds at a path, or null.</summary>
    public LocalEntry? Find(string path)
    {
        if (!_folders.TryGetValue(SyncFolder.ParentOf(path), out var block))
        {
            return null;
        }

        var (flag, wanted) = BytesOf(path.AsSpan(path.LastIndexOf('/') + 1));
        for (ReadOnlySpan<byte> rest = block; !rest.IsEmpty;)
        {
            var entry = Next(ref rest);
            if ((entry.Kind & RawName) == flag && entry.Name.SequenceEqual(wanted))
            {
                return EntryOf(entry.Kind, entry.Stamp);
            }
        }

        return null;
    }

    /// <summary>Replaces what a folder holds.</summary>
    /// <param name="folder">Path of the folder.</param>
    /// <param name="entries">Its entries, by path.</param>
    public void Set(string folder, IEnumerable<KeyValuePair<string, LocalEntry>> entries)
    {
        using var block = new MemoryStream();
        foreach (var (path, entry) in entries)
        {
            var (flag, name) = BytesOf(path.AsSpan(path.LastIndexOf('/') + 1));
            var stamp = Encoding.UTF8.GetBytes(entry.Stamp);
            Span<byte> head = [(byte)((byte)entry.Kind | flag), 0, 0, checked((byte)stamp.Length)];
            BinaryPrimitives.WriteUInt16LittleEndian(head[1..], checked((ushort)name.Length));
            block.Write(head);
            block.Write(name);
            block.Write(stamp);
        }

        _folders[folder] = block.ToArray();
    }

    /// <summary>Changes one entry of a folder.</summary>
    public void SetEntry(string path, LocalEntry entry)
    {
        var folder = SyncFolder.ParentOf(path);
        var entries = Read(folder) ?? new(StringComparer.Ordinal);
        entries[path] = entry;
        Set(folder, entries);
    }

    /// <summary>Forgets a folder. Returns the paths of what it held, or null when it was not there.</summary>
    public IReadOnlyCollection<string>? Remove(string folder)
    {
        var entries = Read(folder);
        _folders.Remove(folder);
        return entries?.Keys;
    }

    /// <summary>Every entry, as a list of its own.</summary>
    public Dictionary<string, LocalEntry> ToEntries() => _folders.Keys.SelectMany(folder => Read(folder) ?? new(StringComparer.Ordinal)).ToDictionary(StringComparer.Ordinal);

    // The kind, the length of the name and the one of the stamp come first.
    private static BlockEntry Next(ref ReadOnlySpan<byte> rest)
    {
        var (kind, nameLength, stampLength) = (rest[0], BinaryPrimitives.ReadUInt16LittleEndian(rest[1..]), rest[3]);
        var entry = new BlockEntry(kind, rest.Slice(4, nameLength), rest.Slice(4 + nameLength, stampLength));
        rest = rest[(4 + nameLength + stampLength)..];
        return entry;
    }

    private static LocalEntry EntryOf(byte kind, ReadOnlySpan<byte> stamp) => new((EntryKind)(kind & ~RawName), Encoding.UTF8.GetString(stamp));

    private static string NameOf(byte kind, ReadOnlySpan<byte> name) =>
        (kind & RawName) == 0 ? Encoding.UTF8.GetString(name) : new string(MemoryMarshal.Cast<byte, char>(name));

    private static (byte Flag, byte[] Name) BytesOf(ReadOnlySpan<char> name)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(name)];
        Encoding.UTF8.GetBytes(name, bytes);
        return IsValid(name) ? ((byte)0, bytes) : (RawName, MemoryMarshal.AsBytes(name).ToArray());
    }

    private static bool IsValid(ReadOnlySpan<char> name)
    {
        while (!name.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(name, out _, out var length) != System.Buffers.OperationStatus.Done)
            {
                return false;
            }

            name = name[length..];
        }

        return true;
    }

    private readonly ref struct BlockEntry(byte kind, ReadOnlySpan<byte> name, ReadOnlySpan<byte> stamp)
    {
        public byte Kind { get; } = kind;

        public ReadOnlySpan<byte> Name { get; } = name;

        public ReadOnlySpan<byte> Stamp { get; } = stamp;
    }
}
