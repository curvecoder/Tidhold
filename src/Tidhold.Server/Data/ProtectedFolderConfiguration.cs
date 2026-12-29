using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

internal sealed class ProtectedFolderConfiguration : IEntityTypeConfiguration<ProtectedFolder>
{
    public void Configure(EntityTypeBuilder<ProtectedFolder> builder)
    {
        builder.ToTable("ProtectedFolders");
        builder.HasKey(folder => folder.Id);
        builder.Property(folder => folder.Path).IsRequired();
        builder.Property(folder => folder.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(folder => folder.UnlockedUntil).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(folder => new { folder.OwnerId, folder.Path }).IsUnique();
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(folder => folder.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
