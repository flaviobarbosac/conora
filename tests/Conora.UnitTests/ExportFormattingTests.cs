using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class ExportFormattingTests
{
    [Fact]
    public void Entry_description_falls_back_to_category_then_lancamento()
    {
        Assert.Equal("Mercado", DashboardService.EntryDescription("Mercado", "Alimentação"));
        Assert.Equal("Alimentação", DashboardService.EntryDescription("  ", "Alimentação"));
        Assert.Equal("Alimentação", DashboardService.EntryDescription(null, "Alimentação"));
        Assert.Equal("Lançamento", DashboardService.EntryDescription(null, null));
    }

    [Fact]
    public void Workbook_title_is_portuguese_month_name()
    {
        Assert.Equal("Relatório de Novembro de 2026", ReportWorkbookBuilder.Title("2026-11"));
        Assert.Equal("Relatório de Janeiro de 2027", ReportWorkbookBuilder.Title("2027-01"));
    }
}
