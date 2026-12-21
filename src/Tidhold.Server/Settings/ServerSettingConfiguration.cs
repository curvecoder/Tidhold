using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Tidhold.Server.Settings;

/// <summary>Table of the settings changed in the administration (ADR 0024).</summary>
internal sealed class ServerSettingConfiguration : IEntityTypeConfiguration<ServerSetting>
{
    public void Configure(EntityTypeBuilder<ServerSetting> builder)
    {
        builder.HasKey(setting => setting.Key);
        builder.Property(setting => setting.Key).HasMaxLength(256);

        // An encrypted secret is several times longer than the value it protects.
        builder.Property(setting => setting.Value).HasMaxLength(16_384);
        builder.Property(setting => setting.UpdatedBy).HasMaxLength(256);
    }
}
