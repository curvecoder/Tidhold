using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Tests;

public sealed class RequestExceptionPolicyTests
{
    [Fact]
    public void StatusCodeOf_ABodyOverTheLimit_Is413()
    {
        var exception = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        RequestExceptionPolicy.StatusCodeOf(exception).Should().Be(StatusCodes.Status413PayloadTooLarge);
    }

    [Fact]
    public void IsServerFault_ABodyOverTheLimit_IsFalse()
    {
        // A client can send these at will: logged as errors with a stack trace, they would fill the journal and hide real faults.
        var exception = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        RequestExceptionPolicy.IsServerFault(exception).Should().BeFalse();
    }

    [Fact]
    public void IsServerFault_AnyOtherException_IsTrue()
    {
        RequestExceptionPolicy.IsServerFault(new InvalidOperationException("A bug.")).Should().BeTrue();
    }
}
