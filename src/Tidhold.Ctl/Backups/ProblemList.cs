using System.Globalization;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// The problems met while making or checking a copy. Only the first ones are kept word for word: a disk that fails can
/// give one per file, and the manifest and the status must stay small.
/// </summary>
internal sealed class ProblemList
{
    private const int Listed = 20;

    private readonly List<string> _problems = [];
    private int _unlisted;

    public bool IsEmpty => _problems.Count == 0;

    /// <summary>Every problem met, the ones left out of the list included.</summary>
    public int Count => _problems.Count + _unlisted;

    public void Add(string problem)
    {
        if (_problems.Count < Listed)
        {
            _problems.Add(problem);
        }
        else
        {
            _unlisted++;
        }
    }

    public IReadOnlyList<string> ToList() =>
        _unlisted == 0 ? [.. _problems] : [.. _problems, string.Create(CultureInfo.InvariantCulture, $"{_unlisted} more problems are not listed.")];
}
