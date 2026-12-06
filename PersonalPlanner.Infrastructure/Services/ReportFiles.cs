using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class ReportFiles
{
    public Task SaveAsync(string path, IReadOnlyList<string[]> rows) => Task.Run(() =>
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".xlsx":
                using (var book = new XLWorkbook())
                {
                    var sheet = book.AddWorksheet("Báo cáo");
                    for (var row = 0; row < rows.Count; row++)
                        for (var col = 0; col < rows[row].Length; col++)
                            sheet.Cell(row + 1, col + 1).Value = rows[row][col];
                    sheet.Row(1).Style.Font.Bold = true;
                    sheet.Columns().Width = 30;
                    book.SaveAs(path);
                }
                break;
            case ".pdf":
                SavePdf(path, rows);
                break;
            default:
                File.WriteAllLines(path, rows.Select(row => string.Join(",", row.Select(CsvCell))), new UTF8Encoding(true));
                break;
        }
    });

    private static string CsvCell(string text)
    {
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0]))
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static void SavePdf(string path, IReadOnlyList<string[]> rows)
    {
        lock (typeof(ReportFiles))
        {
            GlobalFontSettings.FontResolver ??= new WindowsFont();
            using var document = new PdfDocument();
            document.Info.Title = "Báo cáo học tập";
            var font = new XFont("Segoe UI", 10);
            var heading = new XFont("Segoe UI", 19, XFontStyleEx.Bold);
            using var enumerator = rows.GetEnumerator();
            var pending = enumerator.MoveNext();
            var pageNumber = 0;
            do
            {
                var page = document.AddPage();
                page.Size = PdfSharp.PageSize.A4;
                using var canvas = XGraphics.FromPdfPage(page);
                canvas.DrawString("Báo cáo học tập", heading, XBrushes.DarkGreen, new XPoint(42, 48));
                var y = 78;
                while (pending && y < page.Height.Point - 50)
                {
                    var cells = enumerator.Current;
                    var width = (page.Width.Point - 84) / Math.Max(1, cells.Length);
                    for (var i = 0; i < cells.Length; i++)
                    {
                        var value = cells[i];
                        while (value.Length > 2 && canvas.MeasureString(value, font).Width > width - 10)
                            value = value[..^2].TrimEnd('…') + "…";
                        canvas.DrawString(value, font, XBrushes.Black, new XPoint(42 + i * width, y));
                    }
                    y += 19;
                    pending = enumerator.MoveNext();
                }
                canvas.DrawString((++pageNumber).ToString(CultureInfo.InvariantCulture), font, XBrushes.Gray,
                    new XPoint(page.Width.Point - 52, page.Height.Point - 30));
            } while (pending);
            document.Save(path);
        }
    }

    private sealed class WindowsFont : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
            new(bold ? "segoeuib.ttf" : "segoeui.ttf");

        public byte[] GetFont(string faceName) =>
            File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), faceName));
    }
}
