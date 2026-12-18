using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Infrastructure.Billing;
using Conora.Infrastructure.Persistence;
using Conora.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Conora.UnitTests;

public class JourneyAbandonmentTimelineTests
{
    [Fact]
    public async Task Timeline_interleaves_screens_and_entries_and_drops_noise()
    {
        var now = DateTime.UtcNow;
        var launched = User.Create("Ana", "ana-abandono@example.com");
        var stopped = User.Create("Bruno", "bruno-abandono@example.com");
        var tenant = new FakeTenant();
        await using var db = CreateDb(tenant);
        db.Users.AddRange(launched, stopped);
        await db.SaveChangesAsync();

        tenant.Set(launched.Id);
        db.Entries.Add(Entry.Create(EntryType.Expense, 10m, now, "Mercado", "2026-12"));
        db.AuditEvents.Add(Audit("Journey", "Navigate", """{"path":"/orcamento"}""", now.AddMinutes(-30)));
        db.AuditEvents.Add(Audit("Entry", "EntryCreated", "{}", now.AddMinutes(-20)));
        db.AuditEvents.Add(Audit("Gemini", "GeminiUsed", "{}", now.AddMinutes(-19)));
        db.AuditEvents.Add(Audit("Journey", "Navigate", """{"path":"/lancamentos"}""", now.AddMinutes(-10)));
        db.AuditEvents.Add(Audit("Entry", "EntryCreated", "{}", now.AddMinutes(-9)));
        db.AuditEvents.Add(Audit("DevicePushToken", "PushSent", "{}", now.AddMinutes(-8)));
        db.AuditEvents.Add(Audit("Journey", "Navigate", """{"path":"/orcamento"}""", now.AddDays(-40)));
        var removed = Audit("Entry", "EntryDeleted", "{}", now.AddMinutes(-7));
        removed.DeletedAt = now;
        db.AuditEvents.Add(removed);
        await db.SaveChangesAsync();

        tenant.Set(stopped.Id);
        db.AuditEvents.Add(Audit("Journey", "Login", """{"path":"/"}""", now.AddHours(-2)));
        db.AuditEvents.Add(Audit("Journey", "Navigate", """{"path":"/onboarding"}""", now.AddHours(-1)));
        await db.SaveChangesAsync();

        var rows = await new ConsoleRepository(db, Options.Create(new HotmartOptions()))
            .ListJourneyAbandonmentAsync(CancellationToken.None);

        var ana = Assert.Single(rows, row => row.UsuarioId == launched.Id);
        Assert.True(ana.HasEntry);
        Assert.Equal("/orcamento", ana.FirstPath);
        Assert.Equal("/lancamentos", ana.LastPath);
        Assert.Equal(
            ["Navigate", "EntryCreated", "Navigate", "EntryCreated"],
            ana.Timeline.Select(step => step.Kind).ToArray());
        Assert.Equal("/orcamento", ana.Timeline[0].Path);
        Assert.Null(ana.Timeline[1].Path);
        Assert.Equal("/lancamentos", ana.Timeline[2].Path);
        Assert.True(ana.Timeline[0].At < ana.Timeline[1].At);
        Assert.True(ana.Timeline[1].At < ana.Timeline[2].At);

        var bruno = Assert.Single(rows, row => row.UsuarioId == stopped.Id);
        Assert.False(bruno.HasEntry);
        Assert.Equal(["Login", "Navigate"], bruno.Timeline.Select(step => step.Kind).ToArray());
        Assert.Equal("/", bruno.Timeline[0].Path);
        Assert.DoesNotContain(rows, row => row.Timeline.Any(step => step.At < now.AddDays(-30)));
    }

    [Fact]
    public async Task Timeline_keeps_the_two_hundred_most_recent_people()
    {
        var now = DateTime.UtcNow;
        var tenant = new FakeTenant();
        await using var db = CreateDb(tenant);
        for (var i = 0; i < 201; i++)
        {
            var user = User.Create($"Pessoa {i}", $"pessoa-{i}@abandono.example");
            db.Users.Add(user);
            await db.SaveChangesAsync();
            tenant.Set(user.Id);
            db.AuditEvents.Add(Audit("Journey", "Navigate", """{"path":"/"}""", now.AddMinutes(-i)));
            await db.SaveChangesAsync();
        }

        var rows = await new ConsoleRepository(db, Options.Create(new HotmartOptions()))
            .ListJourneyAbandonmentAsync(CancellationToken.None);

        Assert.Equal(200, rows.Count);
        Assert.DoesNotContain(rows, row => row.Email == "pessoa-200@abandono.example");
        Assert.All(rows, row => Assert.Single(row.Timeline));
    }

    private static AuditEvent Audit(string entity, string action, string details, DateTime at)
    {
        var audit = AuditEvent.Create(entity, Guid.NewGuid().ToString(), action, "user", "corr", details);
        typeof(AuditEvent).GetProperty(nameof(AuditEvent.TimestampUtc))!.SetValue(audit, at);
        return audit;
    }

    private static AppDbContext CreateDb(FakeTenant tenant)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options, tenant);
    }

    private sealed class FakeTenant : ITenantContext
    {
        public Guid? UsuarioId { get; private set; }
        public bool IsAuthenticated => UsuarioId is not null;
        public void Set(Guid usuarioId) => UsuarioId = usuarioId;
        public void AdoptClient(Guid clientUsuarioId) => UsuarioId = clientUsuarioId;
    }
}
