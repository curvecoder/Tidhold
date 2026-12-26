using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Desktop.Texts;

/// <summary>Problems of the engine in the words of the interface.</summary>
internal static class ProblemText
{
    public static string Of(LinkProblem problem) => UserText.Of($"problem.{Camel(problem.Kind.ToString())}", problem.Subject, problem.Other);

    public static string Of(ServerUnavailableException exception) => UserText.Of($"problem.server{exception.Problem}");

    /// <summary>An expected failure: the server's in the language of the interface, the system's in its own words.</summary>
    public static string Of(Exception exception) => exception is ServerUnavailableException unavailable ? Of(unavailable) : exception.Message;

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
