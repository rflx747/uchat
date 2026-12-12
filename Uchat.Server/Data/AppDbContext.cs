using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data.Entities;

namespace Uchat.Server.Data;

public class AppDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<UserTask> Tasks => Set<UserTask>();
    public DbSet<UserContact> Contacts => Set<UserContact>();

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
    }
}