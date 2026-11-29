using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data.Entities;

namespace Uchat.Server.Data;

// Главный класс для работы с базой данных через EF Core
public class AppDbContext : DbContext
{
    // Таблицы в базе данных
    public DbSet<User> Users => Set<User>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();
    public DbSet<Message> Messages => Set<Message>();

    // Настройка подключения к SQLite
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            var dbPath = Path.Combine(AppContext.BaseDirectory, "uchat.db");
            optionsBuilder.UseSqlite($"Data Source={dbPath}");
        }
    }

    // Доп. правила, ключи и индексы для таблиц
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Уникальный индекс: нельзя зарегистрировать двух пользователей с одинаковым логином
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();

        // Составной ключ: один и тот же пользователь не может дважды состоять в одном чате
        modelBuilder.Entity<ChatMember>()
            .HasKey(cm => new { cm.ChatId, cm.UserId });

        // Индекс по чату и времени отправки, чтобы история сообщений загружалась быстрее
        modelBuilder.Entity<Message>()
            .HasIndex(m => new { m.ChatId, m.SentAtUtc });
    }
}