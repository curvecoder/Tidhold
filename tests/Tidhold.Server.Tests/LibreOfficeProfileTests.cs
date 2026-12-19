using AwesomeAssertions;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Tests;

public sealed class LibreOfficeProfileTests
{
    [Fact]
    public void Write_WhenAConversionStarts_TurnsOffMacrosAndLinkUpdates()
    {
        var directory = Directory.CreateTempSubdirectory("tidhold-profile-");
        try
        {
            LibreOfficeProfile.Write(directory.FullName);

            var settings = File.ReadAllText(Path.Combine(directory.FullName, "user", "registrymodifications.xcu"));
            settings.Should().Contain("""<prop oor:name="DisableMacrosExecution" oor:op="fuse"><value>true</value></prop>""")
                .And.Contain("""<prop oor:name="MacroSecurityLevel" oor:op="fuse"><value>3</value></prop>""")
                .And.Contain("/org.openoffice.Office.Writer/Content/Update")
                .And.Contain("/org.openoffice.Office.Calc/Content/Update");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
