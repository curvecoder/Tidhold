using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;

namespace Tidhold.Server.Data;

/// <summary>Columns Tidhold adds to the accounts of ASP.NET Core Identity.</summary>
internal sealed class TidholdUserConfiguration : IEntityTypeConfiguration<TidholdUser>
{
    public void Configure(EntityTypeBuilder<TidholdUser> builder)
    {
        builder.Property(user => user.Language).HasMaxLength(LanguageTag.MaximumLength);
        builder.Property(user => user.NotificationEmail).HasMaxLength(EmailAddress.MaximumLength);
        builder.Property(user => user.NtfyTopic).HasMaxLength(NtfyTopic.MaximumLength);
    }
}
