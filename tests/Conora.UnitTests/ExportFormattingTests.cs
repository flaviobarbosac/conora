using System.Text;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class ExportFormattingTests
{
    [Fact]
    public void Money_csv_uses_pt_BR_decimal_comma()
    {
        Assert.Equal("1234,56", DashboardService.MoneyCsv(1234.56m));
        Assert.Equal("0,00", DashboardService.MoneyCsv(0m));
        Assert.Equal("10,50", DashboardService.MoneyCsv(10.5m));
    }

    [Fact]
    public void Entry_description_falls_back_to_category_then_lancamento()
    {
        Assert.Equal("Mercado", DashboardService.EntryDescription("Mercado", "Alimentação"));
        Assert.Equal("Alimentação", DashboardService.EntryDescription("  ", "Alimentação"));
        Assert.Equal("Alimentação", DashboardService.EntryDescription(null, "Alimentação"));
        Assert.Equal("Lançamento", DashboardService.EntryDescription(null, null));
    }

    [Fact]
    public void Csv_header_starts_with_Conora_and_month_title()
    {
        var sb = new StringBuilder();
        DashboardService.AppendConoraHeader(sb, "2026-12");

        var lines = sb.ToString().Replace("\r\n", "\n").Split('\n');
        Assert.Equal("Conora", lines[0]);
        Assert.Equal("Relatório de Dezembro de 2026", lines[1]);
        Assert.Equal("", lines[2]);
    }

    [Fact]
    public void Workbook_title_is_portuguese_month_name()
    {
        Assert.Equal("Relatório de Novembro de 2026", ReportWorkbookBuilder.Title("2026-11"));
        Assert.Equal("Relatório de Janeiro de 2027", ReportWorkbookBuilder.Title("2027-01"));
    }
}
