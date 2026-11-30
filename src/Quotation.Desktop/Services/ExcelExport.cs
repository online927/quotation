using Quotation.Contracts;

namespace Quotation.Desktop.Services;

/// <summary>
/// Round 44 (N10): "Export to Excel" on the lists. The server makes the .xlsx from exactly the columns and rows shown (all
/// of them, with the current search and filters); it is saved in the PDF folder (Documents\Quotations unless changed) as
/// "{List} {dd-MMM-yyyy}.xlsx", and a corner message offers to open it.
/// </summary>
public static class ExcelExport
{
    public static async Task<string> SaveAsync(AppSession session, INavigator navigator, string list, IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var bytes = await session.Api.ExportXlsxAsync(new ExportRequest(list, headers, rows));
        var name = new string($"{list} {DateTime.Today:dd-MMM-yyyy}.xlsx".Select(c => "\\/:*?\"<>|'".Contains(c) ? '-' : c).ToArray());
        var path = session.Documents.Save(bytes, name, session.Documents.Folder);
        navigator.Toast($"Saved: {name}", "Open", () => session.Documents.Open(path), 10);
        return path;
    }
}
