using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class FinanceDomainTests
{
    [Fact]
    public void System_categories_match_the_official_chart()
    {
        var roots = SystemCategories.All.Where(c => c.Level == CategoryLevel.Root).ToList();
        Assert.Equal(2, roots.Count);
        Assert.Contains(roots, c => c.Code == "BUDGET");
        Assert.Contains(roots, c => c.Code == "PATRIMONY");
        Assert.DoesNotContain(SystemCategories.All, c => c.Name.Contains("líquido", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(250, SystemCategories.All.Count(c => c.Level == CategoryLevel.Analytical));
        Assert.Equal(SystemCategories.All.Count, SystemCategories.All.Select(c => c.Code).Distinct().Count());

        var codes = SystemCategories.All.Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        Assert.All(SystemCategories.All.Where(c => c.ParentCode is not null), c => Assert.Contains(c.ParentCode!, codes));

        var income = SystemCategories.All.First(c => c.Code == "INC");
        Assert.Equal("BUDGET", income.ParentCode);
        Assert.Equal(CategoryLevel.Group, income.Level);

        var expense = SystemCategories.All.First(c => c.Code == "EXPENSE");
        Assert.Equal("BUDGET", expense.ParentCode);
        var discounts = SystemCategories.All.First(c => c.Code == "DISC");
        Assert.Equal("EXPENSE", discounts.ParentCode);
        Assert.Equal("Descontos sobre renda", discounts.Name);
        Assert.Equal("PATRIMONY", SystemCategories.All.First(c => c.Code == "ASSET").ParentCode);
        Assert.Equal("PATRIMONY", SystemCategories.All.First(c => c.Code == "LIAB").ParentCode);
        Assert.Equal("Bens de uso", SystemCategories.All.First(c => c.Code == "ASSET_USE").Name);
        Assert.Contains(SystemCategories.All, c => c.Code is "LIFE_SHORT" or "LIFE_MID" or "LIFE_LONG");

        var tithe = SystemCategories.All.First(c => c.Code == SystemCategories.Tithe);
        Assert.Equal(CategorySection.Social, tithe.Section);
        Assert.Equal("SOC_DONATE", tithe.ParentCode);
        Assert.Equal("Dizimo", tithe.Name);
        Assert.Equal("Livros e materiais didaticos", SystemCategories.All.First(c => c.Code == "ESS_BOOKS").Name);
        Assert.All(SystemCategories.All, c => Assert.Equal(c.Name, CategoryNames.Plain(c.Name)));
    }

    [Fact]
    public void SyncFromDefinition_reparents_and_renames_orphan_system_group()
    {
        var expenseId = Guid.NewGuid();
        var ess = Category.CreateSystem(
            new SystemCategoryDefinition("ESS", "Essencial", CategoryLevel.Root, CategorySection.Essential, null, 1),
            parentId: null);

        Assert.Null(ess.ParentId);
        Assert.Equal(CategoryLevel.Root, ess.Level);

        ess.SyncFromDefinition(
            new SystemCategoryDefinition("ESS", "Essencial", CategoryLevel.Group, CategorySection.Essential, "EXPENSE", 2),
            expenseId);

        Assert.Equal(expenseId, ess.ParentId);
        Assert.Equal(CategoryLevel.Group, ess.Level);
        Assert.Equal("Essencial", ess.Name);
    }

    [Fact]
    public void System_category_cannot_be_renamed()
    {
        var account = Category.CreateSystem(SystemCategories.All.First(c => c.Level == CategoryLevel.Analytical), Guid.NewGuid());

        Assert.Throws<SystemCategoryProtectedException>(() => account.EnsureNotSystem());
        Assert.Throws<SystemCategoryProtectedException>(() => account.Rename("Outro"));
    }

    [Fact]
    public void System_analytical_can_toggle_active()
    {
        var account = Category.CreateSystem(SystemCategories.All.First(c => c.Level == CategoryLevel.Analytical), Guid.NewGuid());
        Assert.True(account.IsActive);
        account.SetActive(false);
        Assert.False(account.IsActive);
        account.SetActive(true);
        Assert.True(account.IsActive);
    }

    [Fact]
    public void User_analytical_can_be_renamed()
    {
        var account = Category.CreateAnalytical("Extra", Guid.NewGuid(), CategorySection.Essential);
        account.Rename("Extra 2");
        Assert.Equal("Extra 2", account.Name);
    }

    [Fact]
    public void Transfer_nets_to_zero_across_accounts()
    {
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();
        var entry = Entry.Create(EntryType.Transfer, 100m, DateTime.UtcNow, "Transfer", accountId: from, contraAccountId: to);

        Assert.Equal(0m, entry.BalanceEffects().Sum(e => e.Delta));
        Assert.False(entry.AffectsMonthlyResult);
        Assert.Null(entry.CategoryId);
    }

    [Fact]
    public void Card_payment_is_not_an_expense()
    {
        var entry = Entry.Create(EntryType.CardPayment, 500m, DateTime.UtcNow, "Invoice", accountId: Guid.NewGuid(), creditCardId: Guid.NewGuid());

        Assert.False(entry.AffectsMonthlyResult);
    }

    [Fact]
    public void Card_purchase_competence_is_purchase_month_and_closing_day_moves_invoice()
    {
        var card = CreditCard.Create("Card", 5000m, closingDay: 10, dueDay: 20, paymentAccountId: null);
        var purchase = CardPurchase.Create(card, 300m, new DateTime(2026, 10, 20), 3, Guid.NewGuid(), "TV");

        Assert.Equal("2026-10", purchase.CompetenceYm);
        Assert.Equal("2026-11", purchase.FirstInvoiceYm);

        var plan = purchase.InstallmentPlan();
        Assert.Equal(3, plan.Count);
        Assert.Equal(300m, plan.Sum(p => p.Amount));
        Assert.Equal("2027-01", plan[2].InvoiceYm);
    }

    [Fact]
    public void Reopen_requires_reason()
    {
        var owner = Guid.NewGuid();
        var lockRow = MonthLock.Close("2026-09", owner);

        Assert.Throws<ValidationException>(() => lockRow.Reopen("", owner));

        lockRow.Reopen("Ajuste de lançamento", Guid.NewGuid());
        Assert.False(lockRow.IsClosed);
        Assert.Equal("Ajuste de lançamento", lockRow.ReopenReason);
    }

    [Fact]
    public void Expired_subscription_is_read_only()
    {
        var now = DateTime.UtcNow;
        var sub = WorkspaceSubscription.Activate(PlanKind.Monthly1490, now.AddMonths(-2));

        Assert.False(sub.IsWritable(now));
        Assert.Equal(SubscriptionStatus.Expired, sub.EffectiveStatus(now));
        Assert.Equal(14.90m, WorkspaceSubscription.PriceOf(PlanKind.Monthly1490));
    }

    [Fact]
    public void Competence_add_months_crosses_year()
    {
        Assert.Equal("2027-01", Competence.AddMonths("2026-11", 2));
        Assert.True(Competence.IsValid("2026-10"));
        Assert.False(Competence.IsValid("2026-13"));
    }

    [Fact]
    public void Competence_range_inclusive_counts_start_and_due()
    {
        var months = Competence.RangeInclusive("2026-11", "2027-01");
        Assert.Equal(["2026-11", "2026-12", "2027-01"], months);
    }

    [Fact]
    public void Display_numbers_follow_siblings_and_prefix_children()
    {
        var income = Category.CreateSystem(SystemCategories.All.First(c => c.Code == "INC"), null);
        var salary = Category.CreateAnalytical("Salário", income.Id, CategorySection.Income, 1);
        Assert.Equal("Salario", salary.Name);
        var extra = Category.CreateAnalytical("Extra", income.Id, CategorySection.Income, 2);
        var discount = Category.CreateSystem(SystemCategories.All.First(c => c.Code == "DISC"), null);

        CategoryDisplayNumbers.Apply([income, salary, extra, discount]);

        Assert.Equal("1", income.DisplayNumber);
        Assert.Equal("1.1", salary.DisplayNumber);
        Assert.Equal("1.2", extra.DisplayNumber);
        Assert.Equal("2", discount.DisplayNumber);
    }

    [Fact]
    public void Display_numbers_renumber_after_sibling_removed()
    {
        var income = Category.CreateSystem(SystemCategories.All.First(c => c.Code == "INC"), null);
        var first = Category.CreateAnalytical("A", income.Id, CategorySection.Income, 1);
        var second = Category.CreateAnalytical("B", income.Id, CategorySection.Income, 2);
        var third = Category.CreateAnalytical("C", income.Id, CategorySection.Income, 3);
        CategoryDisplayNumbers.Apply([income, first, second, third]);

        CategoryDisplayNumbers.Apply([income, second, third]);

        Assert.Equal("1.1", second.DisplayNumber);
        Assert.Equal("1.2", third.DisplayNumber);
    }

    [Fact]
    public void Life_project_requires_start_and_due_window()
    {
        var due = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var project = LifeProject.Create("Reserva", 1200m, due, "2026-11", Guid.NewGuid());
        Assert.Equal("2026-11", project.ContributionStartYm);
        Assert.Equal(5, Competence.RangeInclusive(project.ContributionStartYm, Competence.From(project.DueDate)).Count);
        Assert.Throws<ValidationException>(() => project.Update("Reserva", 1200m, due, "2027-04", project.CategoryId));
    }

    [Fact]
    public void Life_project_allows_multiple_projects_on_same_category()
    {
        var due = new DateTime(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var accountId = Guid.NewGuid();
        var first = LifeProject.Create("Viagem", 5000m, due, "2026-10", accountId);
        var second = LifeProject.Create("Reserva", 1200m, due, "2026-10", accountId);
        Assert.Equal(accountId, first.CategoryId);
        Assert.Equal(accountId, second.CategoryId);
        Assert.NotEqual(first.Name, second.Name);
    }

    [Fact]
    public void Life_project_contribution_rejects_a_reversal_past_zero()
    {
        var due = new DateTime(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var project = LifeProject.Create("Reserva", 1200m, due, "2026-10", Guid.NewGuid());
        project.ApplyContribution(100m);
        Assert.Throws<ValidationException>(() => project.ApplyContribution(-250m));
        Assert.Equal(100m, project.AccumulatedAmount);
        project.ApplyContribution(-100m);
        Assert.Equal(0m, project.AccumulatedAmount);
    }

    [Fact]
    public void Month_result_uses_received_income_including_uncategorized()
    {
        var result = MonthBalance.FromReceived(
            receivedIncome: 10_500m,
            discount: 1_500m,
            debt: 500m,
            life: 1_000m,
            essential: 4_000m,
            social: 500m);

        Assert.Equal(3_000m, result);
    }

    [Fact]
    public void Card_purchase_books_each_installment_on_its_invoice_month()
    {
        var card = CreditCard.Create("Visa", 1000m, 10, 17, null);
        var purchase = CardPurchase.Create(card, 100m, new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc), 3, Guid.NewGuid(), "Mercado");

        Assert.Equal(0m, purchase.AmountInCompetence("2026-10"));
        Assert.Equal(33.33m, purchase.AmountInCompetence("2026-11"));
        Assert.Equal(33.33m, purchase.AmountInCompetence("2026-12"));
        Assert.Equal(33.34m, purchase.AmountInCompetence("2027-01"));
        Assert.Equal(100m,
            purchase.AmountInCompetence("2026-11")
            + purchase.AmountInCompetence("2026-12")
            + purchase.AmountInCompetence("2027-01"));
    }
}
