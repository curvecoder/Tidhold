using AwesomeAssertions;
using Tidhold.Server.Dav;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>The names under which shared folders appear in WebDAV (ADR 0029).</summary>
public sealed class DavShareNamesTests
{
    private static readonly Guid First = Guid.Parse("11111111-0000-0000-0000-000000000000");
    private static readonly Guid Second = Guid.Parse("22222222-0000-0000-0000-000000000000");

    [Fact]
    public void NamesOf_WhenTheOwnerNameIsUnique_ReturnsTheFolderAndTheOwner()
    {
        var names = DavShareEndpoints.NamesOf([new IncomingShare(First, "Photos", "Papa", "read")], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        names.Select(name => name.Name).Should().Equal("Photos (Papa)");
    }

    [Fact]
    public void NamesOf_WhenAnotherAccountHasTheSameDisplayName_AddsTheIdEvenWithoutACollision()
    {
        var names = DavShareEndpoints.NamesOf([new IncomingShare(First, "Docs", "Papa", "read")], new HashSet<string>(["Papa"], StringComparer.OrdinalIgnoreCase));

        names.Select(name => name.Name).Should().Equal("Docs (Papa) [11111111]");
    }

    [Fact]
    public void NamesOf_WhenTheOwnerNameHoldsSlashes_ReplacesThem()
    {
        var names = DavShareEndpoints.NamesOf([new IncomingShare(Second, "Docs", "Ana/Bob\\C", "read")], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        names.Select(name => name.Name).Should().Equal("Docs (Ana-Bob-C)");
    }
}
