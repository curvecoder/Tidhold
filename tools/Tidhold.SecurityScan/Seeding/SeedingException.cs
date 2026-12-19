namespace Tidhold.SecurityScan.Seeding;

/// <summary>The test instance refused a step of the seeding; the message names the request and quotes the answer.</summary>
public sealed class SeedingException : Exception
{
    public SeedingException()
    {
    }

    public SeedingException(string message)
        : base(message)
    {
    }

    public SeedingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
