using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class MilestoneNoticeTests
{
    private static MilestoneDefinition Def(string key) => MilestoneCatalog.ByKey(key)!;

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    [InlineData(2, false)]
    public void Send_window_is_daytime_in_brazil(int hour, bool inside)
    {
        Assert.Equal(inside, MilestoneNoticeCopy.InSendWindow(new DateTime(2026, 12, 3, hour, 0, 0)));
    }

    [Fact]
    public void Headline_uses_the_position_in_the_journey()
    {
        Assert.Equal("O 1º marco é seu", MilestoneNoticeCopy.Headline(Def("budget-half-filled")));
        Assert.Equal("O 2º marco é seu", MilestoneNoticeCopy.Headline(Def("first-month-closed")));
        Assert.Equal("O 7º marco é seu", MilestoneNoticeCopy.Headline(Def("project-progress")));
    }

    [Fact]
    public void Every_catalog_milestone_has_its_own_achievement_text_without_ages()
    {
        var texts = MilestoneCatalog.Ordered.Select(MilestoneNoticeCopy.Achievement).ToList();

        Assert.Equal(texts.Count, texts.Distinct().Count());
        Assert.All(texts, text => Assert.DoesNotContain("anos", text));
        Assert.All(texts, text => Assert.DoesNotContain("Você conquistou o marco", text));
    }

    [Fact]
    public void Next_walks_the_catalog_and_ends_after_the_last()
    {
        Assert.Equal("first-month-closed", MilestoneNoticeCopy.Next(Def("budget-half-filled"))!.Key);
        Assert.Null(MilestoneNoticeCopy.Next(Def("project-progress")));
    }

    [Fact]
    public void Push_text_for_one_and_for_many()
    {
        var def = Def("first-month-closed");
        Assert.Equal("O 2º marco é seu", MilestoneNoticeCopy.PushTitle(def, 1));
        Assert.Equal("Primeiro mês fechado. Veja a sua conquista.", MilestoneNoticeCopy.PushBody(def, 1));
        Assert.Equal("3 marcos novos são seus", MilestoneNoticeCopy.PushTitle(def, 3));
        Assert.Contains("Veja as suas conquistas", MilestoneNoticeCopy.PushBody(def, 3));
    }

    [Fact]
    public void Email_celebrates_and_points_to_the_next_milestone()
    {
        var email = ConoraEmailCatalog.MilestoneAchieved("Maria", Def("first-month-closed"), 1, "https://conora.com.br/app/marcos");

        Assert.Equal("marco", email.Key);
        Assert.Equal("O 2º marco é seu: Primeiro mês fechado", email.Subject);
        Assert.Equal("Maria, o 2º marco é seu.", email.Content.Title);
        Assert.Contains(email.Content.Paragraphs, p => p.Contains("Três meses seguidos no azul"));
        Assert.Contains(email.Content.Paragraphs, p => p.Contains("a gente comemora junto"));
        Assert.Equal("https://conora.com.br/app/marcos", email.Content.ActionUrl);
    }

    [Fact]
    public void Email_for_the_last_milestone_closes_the_journey()
    {
        var email = ConoraEmailCatalog.MilestoneAchieved("Maria", Def("project-progress"), 2, "https://conora.com.br/app/marcos");

        Assert.Contains(email.Content.Paragraphs, p => p.Contains("2 marcos de uma vez"));
        Assert.Contains(email.Content.Paragraphs, p => p.Contains("todos os marcos"));
    }

    [Fact]
    public void Email_is_listed_in_the_previews()
    {
        Assert.NotNull(ConoraEmailCatalog.Find("marco", "https://conora.com.br"));
    }

    [Fact]
    public void Mark_notified_keeps_the_first_time()
    {
        var milestone = UserMilestone.Grant("first-month-closed", 10, 120, new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc));
        var first = new DateTime(2026, 12, 3, 11, 0, 0, DateTimeKind.Utc);

        Assert.Null(milestone.NotifiedAtUtc);
        milestone.MarkNotified(first);
        milestone.MarkNotified(first.AddHours(1));
        Assert.Equal(first, milestone.NotifiedAtUtc);
    }
}
