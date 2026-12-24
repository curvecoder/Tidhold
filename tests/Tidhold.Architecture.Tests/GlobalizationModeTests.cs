using System.Xml.Linq;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// The server and tidholdctl compose names to one Unicode form. In invariant globalization mode .NET returns non-ASCII
/// text unchanged from Normalize, so a name sent decomposed by macOS was stored as sent. Both programs carry their own
/// ICU, so that neither depends on a system package that an update by tidholdctl would not install.
/// </summary>
public sealed class GlobalizationModeTests
{
    private const string IcuPackage = "Microsoft.ICU.ICU4C.Runtime";
    private const string AppLocalIcu = "System.Globalization.AppLocalIcu";

    [Theory]
    [InlineData("src/Tidhold.Server/Tidhold.Server.csproj")]
    [InlineData("src/Tidhold.Ctl/Tidhold.Ctl.csproj")]
    public void Project_ThatNormalizesNames_DoesNotUseInvariantGlobalization(string project)
    {
        var document = Load(project);

        var invariant = document.Descendants("InvariantGlobalization").Select(element => element.Value.Trim());

        invariant.Should().NotContain(value => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("src/Tidhold.Server/Tidhold.Server.csproj")]
    [InlineData("src/Tidhold.Ctl/Tidhold.Ctl.csproj")]
    public void Project_ThatNormalizesNames_LoadsTheIcuItShips(string project)
    {
        var document = Load(project);

        var package = document.Descendants("PackageReference").SingleOrDefault(element => string.Equals((string?)element.Attribute("Include"), IcuPackage, StringComparison.Ordinal));
        var option = document.Descendants("RuntimeHostConfigurationOption").SingleOrDefault(element => string.Equals((string?)element.Attribute("Include"), AppLocalIcu, StringComparison.Ordinal));

        package.Should().NotBeNull($"{project} must ship ICU with the release");
        option.Should().NotBeNull($"{project} must load the ICU it ships");
        ((string?)option?.Attribute("Value")).Should().Be((string?)package?.Attribute("Version"));
    }

    private static XDocument Load(string project) => XDocument.Load(Path.Combine(SolutionDirectory.Path, project));
}
