using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Api;
using Tidhold.Server.Calendars;
using Tidhold.Server.Chat;
using Tidhold.Server.Dav;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Data;

/// <summary>The single database of the instance: accounts and, in later lots, groups, shares and links.</summary>
internal sealed class TidholdDbContext(DbContextOptions<TidholdDbContext> options)
    : IdentityDbContext<TidholdUser, TidholdRole, Guid>(options)
{
    // Fixed values: seeded rows are part of the migrations, which must not change each time they are generated.
    private static readonly Guid AdministratorRoleId = new("5b1f3c0e-2d7a-4c1e-9a61-3f0c8e2b7d41");

    public DbSet<AccountLink> AccountLinks => Set<AccountLink>();

    public DbSet<BlockedNetwork> BlockedNetworks => Set<BlockedNetwork>();

    /// <summary>Networks administration and the signed-in area answer from (ADR 0039).</summary>
    public DbSet<AllowedNetwork> AllowedNetworks => Set<AllowedNetwork>();

    public DbSet<UserGroup> Groups => Set<UserGroup>();

    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();

    public DbSet<UserHome> UserHomes => Set<UserHome>();

    public DbSet<Share> Shares => Set<Share>();

    public DbSet<ShareGrant> ShareGrants => Set<ShareGrant>();

    public DbSet<PublicLink> PublicLinks => Set<PublicLink>();

    public DbSet<ProtectedFolder> ProtectedFolders => Set<ProtectedFolder>();

    public DbSet<UserGroupMember> GroupMembers => Set<UserGroupMember>();

    public DbSet<HomeMove> HomeMoves => Set<HomeMove>();

    public DbSet<TrashItem> TrashItems => Set<TrashItem>();

    public DbSet<FileVersion> FileVersions => Set<FileVersion>();

    public DbSet<DeletedAccount> DeletedAccounts => Set<DeletedAccount>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<AppPassword> AppPasswords => Set<AppPassword>();

    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

    /// <summary>Calendars and address books (ADR 0045).</summary>
    public DbSet<PimCollection> PimCollections => Set<PimCollection>();

    public DbSet<PimObject> PimObjects => Set<PimObject>();

    public DbSet<PimRemoval> PimRemovals => Set<PimRemoval>();

    public DbSet<PimGrant> PimGrants => Set<PimGrant>();

    /// <summary>Entries of the users' activity feeds (ADR 0034).</summary>
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();

    public DbSet<ActivityChannelState> ActivityChannelStates => Set<ActivityChannelState>();

    public DbSet<EmailConfirmation> EmailConfirmations => Set<EmailConfirmation>();

    /// <summary>Settings changed in the administration (ADR 0024).</summary>
    public DbSet<ServerSetting> ServerSettings => Set<ServerSetting>();

    /// <summary>The lockdown, while it lasts (ADR 0040).</summary>
    public DbSet<ServerLockdown> Lockdowns => Set<ServerLockdown>();

    /// <summary>Devices accounts receive notifications on (ADR 0055).</summary>
    public DbSet<Push.PushSubscription> PushSubscriptions => Set<Push.PushSubscription>();

    /// <summary>The server's Web Push key pair (ADR 0055).</summary>
    public DbSet<Push.PushServerKey> PushServerKeys => Set<Push.PushServerKey>();

    /// <summary>Journal of what changed in each home (ADR 0059).</summary>
    public DbSet<Sync.FileChange> FileChanges => Set<Sync.FileChange>();

    /// <summary>Original dates of the files sent by synchronisation clients (ADR 0059).</summary>
    public DbSet<Sync.FileOrigin> FileOrigins => Set<Sync.FileOrigin>();

    /// <summary>Large files that arrive in parts (ADR 0059).</summary>
    public DbSet<Sync.PartialUpload> PartialUploads => Set<Sync.PartialUpload>();

    /// <summary>What each computer leaves out of the folders it synchronises (ADR 0080).</summary>
    public DbSet<Sync.SyncChoices> SyncChoices => Set<Sync.SyncChoices>();

    /// <summary>The linked folders and settings of each computer that synchronises (ADR 0082).</summary>
    public DbSet<Sync.SyncComputer> SyncComputers => Set<Sync.SyncComputer>();

    private static void ApplySyncConfigurations(ModelBuilder builder)
    {
        builder.ApplyConfiguration(new Sync.SyncChoicesConfiguration());
        builder.ApplyConfiguration(new Sync.SyncComputerConfiguration());
    }

    // The optional modules (ADR 0002) keep their tables, even when switched off, so that switching one on again finds its data.
    private static void ApplyModuleConfigurations(ModelBuilder builder)
    {
        builder.ApplyConfiguration(new ConversationConfiguration());
        builder.ApplyConfiguration(new ConversationMemberConfiguration());
        builder.ApplyConfiguration(new ChatMessageConfiguration());
        builder.ApplyConfiguration(new AppPasswordConfiguration());
        builder.ApplyConfiguration(new ApiTokenConfiguration());
        PimConfiguration.Configure(builder);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfiguration(new StorageLocationConfiguration());
        builder.ApplyConfiguration(new UserHomeConfiguration());
        builder.ApplyConfiguration(new ShareConfiguration());
        builder.ApplyConfiguration(new ShareGrantConfiguration());
        builder.ApplyConfiguration(new PublicLinkConfiguration());
        builder.ApplyConfiguration(new ProtectedFolderConfiguration());
        ApplySyncConfigurations(builder);
        builder.ApplyConfiguration(new HomeMoveConfiguration());
        builder.ApplyConfiguration(new TrashItemConfiguration());
        builder.ApplyConfiguration(new FileVersionConfiguration());
        builder.ApplyConfiguration(new DeletedAccountConfiguration());
        builder.ApplyConfiguration(new ServerSettingConfiguration());
        ActivityModel.Configure(builder);
        builder.ApplyConfiguration(new TidholdUserConfiguration());
        Push.PushModel.Configure(builder);
        Sync.SyncModel.Configure(builder);
        ApplyModuleConfigurations(builder);
        builder.Entity<UserGroup>(group =>
        {
            group.ToTable("Groups");
            group.HasIndex(entity => entity.NormalizedName).IsUnique();
            group.Property(entity => entity.Name).HasMaxLength(256);
            group.Property(entity => entity.NormalizedName).HasMaxLength(256);
            group.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            group.HasMany(entity => entity.Members).WithOne().HasForeignKey(member => member.GroupId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<UserGroupMember>(member =>
        {
            member.ToTable("GroupMembers");
            member.HasKey(entity => new { entity.GroupId, entity.UserId });
            member.HasIndex(entity => entity.UserId);
            member.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        NetworkListsModel.Configure(builder);
        builder.Entity<AccountLink>(link =>
        {
            link.HasIndex(entity => entity.TokenHash).IsUnique();
            link.HasIndex(entity => new { entity.UserId, entity.Purpose });
            link.Property(entity => entity.Purpose).HasConversion<string>().HasMaxLength(32);
            link.Property(entity => entity.TokenHash).HasMaxLength(32);

            // SQLite cannot compare dates stored as text. Stored as numbers, expiry can be filtered in the query.
            link.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            link.Property(entity => entity.ExpiresAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            link.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TidholdRole>().HasData(new TidholdRole
        {
            Id = AdministratorRoleId,
            Name = AccountRoles.Administrator,
            NormalizedName = AccountRoles.Administrator.ToUpperInvariant(),
            ConcurrencyStamp = "administrator",
        });
    }
}
