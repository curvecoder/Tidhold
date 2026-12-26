using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Generates requests from a seed: the same seed and the same targets give the same requests, so that a run can be repeated.
/// </summary>
internal sealed class DavRequestGenerator(int seed, DavFuzzSettings settings)
{
    // Weighted towards the methods with bodies and the most handler code behind them.
    private static readonly (string Method, int Weight)[] Methods =
    [
        ("PROPFIND", 14), ("PUT", 10), ("REPORT", 10), ("GET", 7), ("PROPPATCH", 7), ("LOCK", 6), ("COPY", 6), ("MOVE", 6),
        ("OPTIONS", 4), ("HEAD", 4), ("MKCOL", 5), ("DELETE", 4), ("UNLOCK", 4), ("MKCALENDAR", 3), ("POST", 3), (string.Empty, 3),
    ];

    private static readonly int TotalWeight = Methods.Sum(entry => entry.Weight);

    private readonly Random _random = new(seed);
    private int _number;

    public DavRequest Next(DavTargets targets)
    {
        _number++;
        if (_random.Chance(settings.SynchronisationPercent))
        {
            var sync = DavSyncGrammar.Next(_random, _number, targets, settings);
            var (used, wrong) = Credential(DavFamily.Files, targets.UserName);
            return sync with { Credential = used, BrokenAuthorization = wrong };
        }

        var target = DavPathGrammar.Pick(_random, targets);
        var method = Method();
        var path = DavPathGrammar.Mutate(_random, target.Path);
        var headers = DavHeaderGrammar.For(_random, method, path, targets);
        var body = DavBodyGrammar.For(_random, method, target, targets, settings);
        if (body.ContentType is { } contentType)
        {
            headers.Add(new DavHeader("Content-Type", contentType));
        }

        var (credential, broken) = Credential(target.Family, targets.UserName);
        return new DavRequest(_number, method, path, target.Route, headers, body.Bytes, credential, broken, body.ExceedsLimit);
    }

    private string Method()
    {
        var draw = _random.Next(TotalWeight);
        foreach (var (method, weight) in Methods)
        {
            if (draw < weight)
            {
                return method.Length > 0 ? method : Token();
            }

            draw -= weight;
        }

        return "OPTIONS";
    }

    // A method no route maps: unknown words, known ones in lowercase, and the ones of other protocols.
    private string Token() => _random.Next(4) switch
    {
        0 => _random.Word(3, 12).ToUpperInvariant(),
        1 => _random.Pick(["propfind", "Put", "report", "lock"]),
        2 => _random.Pick(["PATCH", "TRACE", "SEARCH", "BIND", "UNBIND", "REBIND", "ACL", "VERSION-CONTROL", "CHECKOUT", "MKWORKSPACE", "ORDERPATCH", "MKREDIRECTREF"]),
        _ => "X-" + _random.Word(1, 8).ToUpperInvariant(),
    };

    private (DavCredential Credential, string Broken) Credential(DavFamily family, string userName)
    {
        if (_random.Chance(settings.WithoutValidCredentialsPercent))
        {
            return _random.Chance(50) ? (DavCredential.None, string.Empty) : (DavCredential.Broken, BrokenAuthorization(userName));
        }

        var opensFiles = family is DavFamily.Files or DavFamily.Shares;
        // Now and then the other scope, which must open nothing of this route (ADR 0045).
        return opensFiles != _random.Chance(4) ? (DavCredential.Files, string.Empty) : (DavCredential.Calendars, string.Empty);
    }

    private string BrokenAuthorization(string userName) => _random.Next(10) switch
    {
        0 => _random.Pick(["Basic", "Basic ", "basic", "Basic  ", "Basic ===="]),
        1 => "Basic !!!" + _random.Word(0, 8),
        2 => "Basic " + Base64(userName),
        3 => "Basic " + Base64(userName + ":"),
        4 => "Basic " + Base64(":" + _random.Word(1, 40)),
        5 => "Basic " + Base64(userName + ":wrong-" + _random.Word(8, 40)),
        6 => "Basic " + Convert.ToBase64String(_random.Bytes(_random.Next(1, 64))),
        7 => "Basic " + Base64(new string('u', _random.Next(256, 4096)) + ":" + _random.Word(1, 10)),
        8 => _random.Pick(["Bearer davfuzz", "Digest username=\"scanner\"", "Negotiate TlRMTVNTUAAB", "NTLM", "Basic\tx"]),
        _ => "Basic " + Base64(userName + ":" + _random.Word(1, 10)).TrimEnd('='),
    };

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}
