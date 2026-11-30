using System.Data;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace GdPcAudit;

internal sealed record ComputerEntry(string Name, string Status, DataRow SummaryRow)
{
    public string RecordedUser => SummaryRow.Table.Columns.Contains("ActiveUser")
        ? Convert.ToString(SummaryRow["ActiveUser"])?.Trim() ?? ""
        : "";
}

internal sealed class AuditReport
{
    public string DirectoryPath { get; }
    public IReadOnlyList<ComputerEntry> Computers { get; }

    public AuditReport(string summaryPath)
    {
        DirectoryPath = Path.GetDirectoryName(Path.GetFullPath(summaryPath))!;
        using var summary = ReadCsv(summaryPath);
        if (!summary.Columns.Contains("ComputerName") || !summary.Columns.Contains("Online"))
            throw new InvalidDataException("Summary.csv must contain ComputerName and Online columns.");

        Computers = summary.Rows.Cast<DataRow>().Select(row =>
        {
            var name = row["ComputerName"].ToString()!.Trim();
            // The script uses each computer name as a single directory name.
            if (name.Length == 0 || name is "." or ".." ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.Contains('/') || name.Contains('\\') || name.Contains(':'))
                throw new InvalidDataException("Summary.csv contains an invalid computer name.");

            var status = bool.TryParse(row["Online"].ToString(), out var online)
                ? (online ? "Online" : "Offline")
                : "Unknown";
            return new ComputerEntry(name, status, row);
        }).OrderBy(pc => pc.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string ComputerFile(ComputerEntry computer, string fileName)
        => Path.Combine(DirectoryPath, computer.Name, fileName);

    public static DataTable ReadCsv(string path)
    {
        using var parser = new TextFieldParser(path, Encoding.UTF8, detectEncoding: true)
        {
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");

        var table = new DataTable();
        try
        {
            var headers = parser.ReadFields();
            if (headers is null || headers.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("The CSV has no usable header.");

            foreach (var header in headers)
                table.Columns.Add(header);

            while (parser.ReadFields() is { } fields)
            {
                if (fields.Length != headers.Length)
                    throw new InvalidDataException("A CSV row has a different number of fields than the header.");
                table.Rows.Add(fields.Cast<object>().ToArray());
            }

            return table;
        }
        catch (Exception ex) when (ex is MalformedLineException or DuplicateNameException)
        {
            table.Dispose();
            throw new InvalidDataException($"Invalid CSV in {Path.GetFileName(path)}. {ex.Message}", ex);
        }
        catch
        {
            table.Dispose();
            throw;
        }
    }
}
