using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Quotation.Server.Services;

/// <summary>
/// Round 44 (N10): a small .xlsx file (one sheet: a bold heading row, then the rows; numbers as numbers) written without
/// any extra library. Opens in Excel, LibreOffice and Google Sheets.
/// </summary>
public static class XlsxWriter
{
    public static byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string path, string text)
            {
                using var w = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
            Add("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Add("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            var name = SecurityElement.Escape(new string(sheetName.Where(c => !"[]:*?/\\".Contains(c)).Take(31).ToArray()).Trim() is { Length: > 0 } n ? n : "Sheet1");
            Add("xl/workbook.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{name}" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Add("xl/styles.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="2"><xf fontId="0"/><xf fontId="1" applyFont="1"/></cellXfs></styleSheet>""");
            var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><sheetData>""");
            var r = 1;
            void Row(IReadOnlyList<string> cells, bool bold)
            {
                sb.Append("<row r=\"").Append(r).Append("\">");
                for (var c = 0; c < cells.Count; c++)
                {
                    var refName = Column(c) + r;
                    var v = cells[c] ?? "";
                    if (!bold && IsNumber(v, out var number))
                        sb.Append("<c r=\"").Append(refName).Append("\"><v>").Append(number.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                    else
                        sb.Append("<c r=\"").Append(refName).Append("\" t=\"inlineStr\"").Append(bold ? " s=\"1\"" : "").Append("><is><t xml:space=\"preserve\">")
                          .Append(SecurityElement.Escape(Clean(v))).Append("</t></is></c>");
                }
                sb.Append("</row>");
                r++;
            }
            Row(headers, true);
            foreach (var row in rows) Row(row, false);
            sb.Append("</sheetData></worksheet>");
            Add("xl/worksheets/sheet1.xml", sb.ToString());
        }
        return ms.ToArray();
    }

    private static string Column(int index)
    {
        var name = "";
        for (index++; index > 0; index = (index - 1) / 26) name = (char)('A' + (index - 1) % 26) + name;
        return name;
    }

    /// <summary>Plain numbers (no leading zero, at most 15 digits) become numbers; "007", phone numbers and codes stay text.</summary>
    private static bool IsNumber(string v, out decimal number)
    {
        number = 0;
        if (v.Length == 0 || v.Length > 16 || (v.Length > 1 && v[0] == '0' && v[1] != '.')) return false;
        return decimal.TryParse(v, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    private static string Clean(string s) => new(s.Where(c => c == '\n' || c == '\t' || !char.IsControl(c)).ToArray());
}
