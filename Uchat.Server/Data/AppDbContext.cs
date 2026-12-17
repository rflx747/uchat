using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Data;

public class AppDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<ChatPinnedMessage> ChatPinnedMessages => Set<ChatPinnedMessage>();
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<MessageComment> MessageComments => Set<MessageComment>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<UserTask> Tasks => Set<UserTask>();
    public DbSet<UserContact> Contacts => Set<UserContact>();
    public DbSet<BlockedUser> BlockedUsers => Set<BlockedUser>();
    public DbSet<ChatBan> ChatBans => Set<ChatBan>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            var dbPath = Path.Combine(AppContext.BaseDirectory, "uchat.db");
            optionsBuilder.UseSqlite($"Data Source={dbPath}");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();

        modelBuilder.Entity<ChatMember>()
            .HasKey(cm => new { cm.ChatId, cm.UserId });

        modelBuilder.Entity<Message>()
            .HasIndex(m => new { m.ChatId, m.SentAtUtc });
        
        modelBuilder.Entity<Message>()
            .HasOne(m => m.ReplyToMessage)
            .WithMany()
            .HasForeignKey(m => m.ReplyToMessageId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CalendarEvent>()
            .HasIndex(e => new { e.UserId, e.StartUtc });

        modelBuilder.Entity<CalendarEvent>()
            .HasIndex(e => new { e.ChatId, e.StartUtc });

        modelBuilder.Entity<CalendarEvent>()
            .HasOne(e => e.Chat)
            .WithMany()
            .HasForeignKey(e => e.ChatId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserTask>()
            .HasIndex(t => new { t.UserId, t.DueDate });

        modelBuilder.Entity<UserTask>()
            .HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<UserContact>()
            .HasKey(uc => new { uc.UserId, uc.ContactUserId });

        modelBuilder.Entity<UserContact>()
            .HasOne(uc => uc.User)
            .WithMany()
            .HasForeignKey(uc => uc.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserContact>()
            .HasOne(uc => uc.ContactUser)
            .WithMany()
            .HasForeignKey(uc => uc.ContactUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ChatPinnedMessage>()
            .HasKey(p => new { p.ChatId, p.MessageId });

        modelBuilder.Entity<ChatPinnedMessage>()
            .HasOne(p => p.Chat)
            .WithMany()
            .HasForeignKey(p => p.ChatId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ChatPinnedMessage>()
            .HasOne(p => p.Message)
            .WithMany()
            .HasForeignKey(p => p.MessageId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MessageReaction>()
            .HasKey(r => new { r.MessageId, r.UserId, r.Emoji });

        modelBuilder.Entity<MessageReaction>()
            .HasOne(r => r.Message)
            .WithMany()
            .HasForeignKey(r => r.MessageId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MessageReaction>()
            .HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<User>()
            .Property(u => u.OnlineVisibility)
            .HasDefaultValue(OnlineVisibility.Everyone);

        modelBuilder.Entity<User>()
            .Property(u => u.AllowSearchByUsername)
            .HasDefaultValue(true);

        modelBuilder.Entity<BlockedUser>()
            .HasIndex(b => new { b.BlockerUserId, b.BlockedUserId })
            .IsUnique();

        modelBuilder.Entity<BlockedUser>()
            .HasOne(b => b.BlockerUser)
            .WithMany()
            .HasForeignKey(b => b.BlockerUserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BlockedUser>()
            .HasOne(b => b.Blocked)
            .WithMany()
            .HasForeignKey(b => b.BlockedUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Chat>()
            .Property(c => c.CommentsEnabled)
            .HasDefaultValue(true);

        modelBuilder.Entity<Chat>()
            .Property(c => c.IsPublic)
            .HasDefaultValue(true);

        modelBuilder.Entity<MessageComment>()
            .HasIndex(c => new { c.MessageId, c.SentAtUtc });

        modelBuilder.Entity<MessageComment>()
            .HasOne(c => c.Message)
            .WithMany()
            .HasForeignKey(c => c.MessageId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MessageComment>()
            .HasOne(c => c.Chat)
            .WithMany()
            .HasForeignKey(c => c.ChatId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MessageComment>()
            .HasOne(c => c.Sender)
            .WithMany()
            .HasForeignKey(c => c.SenderId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Message>()
            .HasIndex(m => new { m.ChatId, m.ThreadRootMessageId, m.SentAtUtc });

        modelBuilder.Entity<Message>()
            .HasOne(m => m.ThreadRootMessage)
            .WithMany()
            .HasForeignKey(m => m.ThreadRootMessageId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<ChatBan>()
            .HasKey(b => new { b.ChatId, b.UserId });

        modelBuilder.Entity<ChatBan>()
            .HasOne(b => b.Chat)
            .WithMany()
            .HasForeignKey(b => b.ChatId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ChatBan>()
            .HasOne(b => b.User)
            .WithMany()
            .HasForeignKey(b => b.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}