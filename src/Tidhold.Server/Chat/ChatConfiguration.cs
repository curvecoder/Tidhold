using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>Tables of the chat module.</summary>
internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.Property(conversation => conversation.Title).HasMaxLength(ChatLimits.TitleMaximumLength);
        builder.Property(conversation => conversation.DirectKey).HasMaxLength(80);
        builder.HasIndex(conversation => conversation.DirectKey).IsUnique();
        builder.Property(conversation => conversation.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasMany(conversation => conversation.Members).WithOne().HasForeignKey(member => member.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(conversation => conversation.CreatorId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ConversationMemberConfiguration : IEntityTypeConfiguration<ConversationMember>
{
    public void Configure(EntityTypeBuilder<ConversationMember> builder)
    {
        builder.HasKey(member => new { member.ConversationId, member.UserId });
        builder.HasIndex(member => member.UserId);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(member => member.LeftAt).HasConversion(new DateTimeOffsetToBinaryConverter());
    }
}

internal sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.Property(message => message.Text).HasMaxLength(ChatLimits.StoredTextMaximumLength);
        builder.Property(message => message.SentAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(message => new { message.ConversationId, message.Id });
        builder.HasOne<Conversation>().WithMany().HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(message => message.AuthorId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(message => message.SubjectId).OnDelete(DeleteBehavior.SetNull);
    }
}
