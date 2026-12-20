using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the deleted accounts whose files are set aside.</summary>
internal sealed class DeletedAccountConfiguration : IEntityTypeConfiguration<DeletedAccount>
{
    public void Configure(EntityTypeBuilder<DeletedAccount> builder)
    {
        builder.Property(account => account.UserName).HasMaxLength(256);
        builder.Property(account => account.DisplayName).HasMaxLength(256);
        builder.Property(account => account.DeletedBy).HasMaxLength(256);
        builder.Property(account => account.DeletedAt).HasConversion(new DateTimeOffsetToBinaryConverter());

        // The removal of a location checks for deleted accounts first; the database refuses it as a last guard.
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(account => account.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
