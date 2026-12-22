using System.Reflection;
using AwesomeAssertions;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Tests;

/// <summary>
/// Pins the level of the settings that protect the server (ADR 0037), so that no later change of the catalog moves one of
/// them to a lower level without this test saying so.
/// </summary>
public sealed class SettingLevelsTests
{
    private static readonly SettingsCatalog Catalog = new();

    [Theory]
    [InlineData("Tidhold:Storage:DataDirectory", "DataLocation")]
    [InlineData("Tidhold:Database:FileName", "DataLocation")]
    [InlineData("Tidhold:Database:BackupDirectory", "DataLocation")]
    [InlineData("Tidhold:DataProtection:KeysDirectory", "DataLocation")]
    [InlineData("Tidhold:Files:DefaultLocationFolder", "DataLocation")]
    [InlineData("Tidhold:Accounts:SetupCodeFile", "DataLocation")]
    [InlineData("Tidhold:Security:LogFile", "DataLocation")]
    [InlineData("Tidhold:Previews:CacheDirectory", "DataLocation")]
    [InlineData("Tidhold:ReverseProxy:KnownProxies", "Access")]
    [InlineData("Tidhold:ReverseProxy:KnownNetworks", "Access")]
    [InlineData("Tidhold:ReverseProxy:ForwardLimit", "Access")]
    [InlineData("Tidhold:Administration:AllowedNetworks", "Access")]
    [InlineData("Tidhold:AllowedNetworks:ClearRequestFile", "DataLocation")]
    [InlineData("Tidhold:Emergency:LockdownRequestFile", "DataLocation")]
    [InlineData("Tidhold:Emergency:AdministratorRecoveryRequestFile", "DataLocation")]
    [InlineData("Tidhold:Emergency:MaximumRecoveryLinkLifetime", "Access")]
    [InlineData("Tidhold:ApiDocument:Enabled", "Access")]
    [InlineData("Tidhold:Hsts:MaxAge", "Access")]
    [InlineData("Tidhold:Interface:AssetCacheDuration", "Access")]
    [InlineData("Tidhold:Accounts:CookieNamePrefix", "Access")]
    [InlineData("Tidhold:Passkeys:ServerDomain", "Access")]
    [InlineData("Tidhold:RateLimiting:ExemptPaths", "Access")]
    [InlineData("Tidhold:RateLimiting:Ipv6PrefixLength", "Access")]
    [InlineData("Tidhold:PublicLinks:RobotsTag", "Access")]
    [InlineData("Tidhold:Previews:LibreOfficePath", "Programs")]
    [InlineData("Tidhold:Previews:ConvertedExtensions", "Programs")]
    [InlineData("Tidhold:Previews:PdfExtensions", "Programs")]
    [InlineData("Tidhold:Thumbnails:SandboxCommand", "Programs")]
    [InlineData("Tidhold:Thumbnails:Loaders", "Programs")]
    [InlineData("Tidhold:Thumbnails:Extensions", "Programs")]
    [InlineData("Tidhold:Notifications:Ntfy:Url", "Destinations")]
    [InlineData("Tidhold:Notifications:Ntfy:AccessToken", "Destinations")]
    [InlineData("Tidhold:Notifications:Email:Host", "Destinations")]
    [InlineData("Tidhold:Notifications:Email:Password", "Destinations")]
    [InlineData("Tidhold:Notifications:Email:To", "Destinations")]
    [InlineData("Tidhold:Notifications:Webhook:Url", "Destinations")]
    [InlineData("Tidhold:Notifications:Webhook:SigningSecret", "Destinations")]
    [InlineData("Tidhold:Notifications:Webhook:ServerName", "Destinations")]
    [InlineData("Tidhold:Activity:NtfyServer", "Destinations")]
    [InlineData("Tidhold:Settings:IgnoreStored", "SettingsScreen")]
    [InlineData("Tidhold:Settings:ReauthenticationLifetime", "SettingsScreen")]
    public void Find_WhenTheSettingDecidesWhereDataLivesOrWhoReachesTheServer_IsSettingsFileOnly(string key, string reason)
    {
        var setting = Catalog.Find(key);

        setting.Should().NotBeNull();
        setting.Level.Should().Be(SettingLevel.FileOnly);
        setting.FileOnlyReason.Should().Be(Enum.Parse<FileOnlyReason>(reason));
    }

    [Theory]
    [InlineData("Tidhold:SignInProtection:AccountMaxFailures")]
    [InlineData("Tidhold:SignInProtection:AccountLockoutDuration")]
    [InlineData("Tidhold:SignInProtection:AddressMaxFailures")]
    [InlineData("Tidhold:SignInProtection:AddressLockoutDuration")]
    [InlineData("Tidhold:SignInProtection:MaximumLockoutDuration")]
    [InlineData("Tidhold:SignInProtection:TrackedAddresses")]
    [InlineData("Tidhold:RateLimiting:PermitLimit")]
    [InlineData("Tidhold:ApiTokens:MaximumPerAccount")]
    [InlineData("Tidhold:ApiTokens:MaximumLifetimeDays")]
    [InlineData("Tidhold:ApiTokens:MaximumNetworks")]
    [InlineData("Tidhold:RateLimiting:Window")]
    [InlineData("Tidhold:Accounts:PasswordMinimumLength")]
    [InlineData("Tidhold:Accounts:PasswordMaximumLength")]
    [InlineData("Tidhold:Accounts:SessionLifetime")]
    [InlineData("Tidhold:Accounts:SessionValidationInterval")]
    [InlineData("Tidhold:Accounts:SecondFactorTimeout")]
    [InlineData("Tidhold:Accounts:RecoveryCodeCount")]
    [InlineData("Tidhold:Accounts:InvitationLifetime")]
    [InlineData("Tidhold:Accounts:ResetLinkLifetime")]
    [InlineData("Tidhold:Accounts:RequestBodyLimit")]
    [InlineData("Tidhold:PublicLinks:PasswordMinimumLength")]
    [InlineData("Tidhold:PublicLinks:PasswordMaximumLength")]
    [InlineData("Tidhold:PublicLinks:UnlockMaxFailures")]
    [InlineData("Tidhold:PublicLinks:UnlockLockoutDuration")]
    [InlineData("Tidhold:PublicLinks:UnlockLifetime")]
    [InlineData("Tidhold:BlockList:MaximumEntries")]
    [InlineData("Tidhold:BlockList:MaximumDuration")]
    [InlineData("Tidhold:AllowedNetworks:MaximumEntries")]
    [InlineData("Tidhold:AutoBan:Enabled")]
    [InlineData("Tidhold:AutoBan:LockoutsBeforeBan")]
    [InlineData("Tidhold:AutoBan:Window")]
    [InlineData("Tidhold:AutoBan:Duration")]
    [InlineData("Tidhold:AutoBan:TrackedAddresses")]
    [InlineData("Tidhold:AutoBan:MaximumEntries")]
    [InlineData("Tidhold:Security:EventInterval")]
    [InlineData("Tidhold:Thumbnails:MaximumPixels")]
    [InlineData("Tidhold:Thumbnails:Timeout")]
    [InlineData("Tidhold:Previews:SourceMaximumBytes")]
    [InlineData("Tidhold:Previews:ConversionTimeout")]
    [InlineData("Tidhold:Notifications:ErrorThreshold")]
    [InlineData("Tidhold:Trash:RetentionDays")]
    [InlineData("Tidhold:Versions:RetentionDays")]
    [InlineData("Tidhold:Versions:MaximumPerFile")]
    [InlineData("Tidhold:Versions:Enabled")]
    [InlineData("Tidhold:Chat:RetentionDays")]
    [InlineData("Tidhold:Activity:RetentionDays")]
    [InlineData("Tidhold:PublicLinks:ExpiredLinkRetention")]
    [InlineData("Tidhold:Passwords:HashMemoryMegabytes")]
    [InlineData("Tidhold:Passwords:HashIterations")]
    [InlineData("Tidhold:Passwords:MaximumConcurrentHashes")]
    [InlineData("Tidhold:Passwords:MaximumHashWait")]
    [InlineData("Tidhold:Passwords:LegacyHashCheckInterval")]
    [InlineData("Tidhold:Passwords:RefuseLeakedPasswords")]
    [InlineData("Tidhold:Calendars:MaximumObjectBytes")]
    [InlineData("Tidhold:Calendars:MaximumRequestBytes")]
    [InlineData("Tidhold:Calendars:MaximumMultigetHrefs")]
    [InlineData("Tidhold:Calendars:MaximumSyncResults")]
    [InlineData("Tidhold:Calendars:MaximumImportBytes")]
    [InlineData("Tidhold:Calendars:MaximumImportObjects")]
    public void Find_WhenTheSettingWeakensAProtection_IsSensitive(string key)
    {
        var setting = Catalog.Find(key);

        setting.Should().NotBeNull();
        setting.Level.Should().Be(SettingLevel.Sensitive);
    }

    [Theory]
    [InlineData("Tidhold:Accounts:DisplayNameMaximumLength")]
    [InlineData("Tidhold:Notifications:Language")]
    [InlineData("Tidhold:Trash:PurgeBatchSize")]
    [InlineData("Tidhold:BlockList:PurgeInterval")]
    [InlineData("Tidhold:Search:MaximumResults")]
    [InlineData("Tidhold:TextEditor:Extensions")]
    [InlineData("Tidhold:TextEditor:MaximumBytes")]
    [InlineData("Tidhold:Thumbnails:Quality")]
    [InlineData("Tidhold:Files:FlushToDiskBytes")]
    [InlineData("Tidhold:Passwords:BusyWarningInterval")]
    [InlineData("Tidhold:Calendars:MaximumCollectionsPerAccount")]
    [InlineData("Tidhold:Calendars:MaximumObjectsPerCollection")]
    [InlineData("Tidhold:Calendars:ChangeRetentionDays")]
    [InlineData("Tidhold:Calendars:NameMaximumLength")]
    [InlineData("Tidhold:Calendars:ObjectsPerRead")]
    public void Find_WhenTheSettingProtectsNothing_IsPlain(string key)
    {
        var setting = Catalog.Find(key);

        setting.Should().NotBeNull();
        setting.Level.Should().Be(SettingLevel.Plain);
    }

    [Fact]
    public void All_WhenASecretIsDeclared_KeepsItInTheSettingsFile()
    {
        var secrets = Catalog.All.Where(setting => setting.IsSecret).ToList();

        secrets.Should().NotBeEmpty().And.OnlyContain(setting => setting.Level == SettingLevel.FileOnly);
    }

    [Theory]
    [InlineData("Tidhold:Notifications:Ntfy:AccessToken")]
    [InlineData("Tidhold:Notifications:Email:Password")]
    [InlineData("Tidhold:Notifications:Webhook:SigningSecret")]
    public void Find_WhenTheSettingIsAKeyOrPassword_IsSecret(string key)
    {
        var setting = Catalog.Find(key);

        setting.Should().NotBeNull();
        setting.IsSecret.Should().BeTrue();
    }

    [Fact]
    public void KeysNamedInLevels_WhenAKeyIsNamed_ExistsInTheCatalog()
    {
        var unknown = SettingsCatalog.KeysNamedInLevels.Where(key => Catalog.Find(key) is null).ToList();

        unknown.Should().BeEmpty("a misspelled key in a level list would leave the setting it meant at the plain level");
    }

    [Fact]
    public void SectionsNamedInLevels_WhenASectionIsNamed_IsTheSectionOfAnOptionsClass()
    {
        // A section may hold no setting the screen can show yet, such as the header dictionary of SecurityHeaders: it is
        // named so that a setting added to it later starts in the settings file.
        var sections = typeof(SettingsCatalog).Assembly.GetTypes()
            .Select(type => type.GetField("SectionName", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue())
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        var unknown = SettingsCatalog.SectionsNamedInLevels.Where(section => !sections.Contains(section)).ToList();

        unknown.Should().BeEmpty("a misspelled section in a level list would leave its settings at the plain level");
    }
}
