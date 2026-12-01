using System.Data;

namespace GdPcAudit;

internal sealed record ProcessHit(ScanObservation Scan, string Name, string ConsoleUser,
    string Pid, string ParentPid, string Path, string CommandLine);

internal sealed record ProcessSearchResult(List<ProcessHit> Hits, int ReadInventories, int MissingInventories,
    List<string> SkippedFiles);

internal static class ProcessSearch
{
    public static ProcessSearchResult Find(AuditHistory history, string name, DateTime? from, DateTime? to,
        string? computerName = null)
    {
        var hits = new List<ProcessHit>();
        var skipped = new List<string>(history.SkippedReports);
        int read = 0, missing = 0;
        var query = Normalize(name);
        IEnumerable<ScanObservation> scans = string.IsNullOrWhiteSpace(computerName)
            ? history.Computers.Values.SelectMany(computerScans => computerScans)
            : history.Computers.GetValueOrDefault(computerName.Trim()) ?? [];

        foreach (var scan in scans.OrderByDescending(scan => scan.Time)
                     .ThenBy(scan => scan.Computer.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (from is { } start && scan.Time.Date < start.Date ||
                to is { } end && scan.Time.Date > end.Date)
                continue;

            var path = scan.Report.ComputerFile(scan.Computer, "Processes.csv");
            try
            {
                using var table = AuditReport.ReadCsv(path);
                if (!table.Columns.Contains("ProcessName"))
                    throw new InvalidDataException("The ProcessName column is missing.");

                read++;
                foreach (DataRow row in table.Rows)
                {
                    var process = Field(row, "ProcessName");
                    if (!string.Equals(Normalize(process), query, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var consoleUser = Field(row, "ActiveUser").Trim();
                    hits.Add(new(scan, process, consoleUser.Length > 0 ? consoleUser : scan.Computer.RecordedUser,
                        Field(row, "PID"), Field(row, "ParentPID"), Field(row, "ExecutablePath"), Field(row, "CommandLine")));
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                missing++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                skipped.Add($"{path}{Environment.NewLine}{ex.Message}");
            }
        }

        return new(hits, read, missing, skipped);
    }

    private static string Field(DataRow row, string name) =>
        row.Table.Columns.Contains(name) ? Convert.ToString(row[name]) ?? "" : "";

    private static string Normalize(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }
}
