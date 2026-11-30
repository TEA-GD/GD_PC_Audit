using System.Data;
using System.Globalization;

namespace GdPcAudit;

internal sealed record ScanObservation(DateTime Time, AuditReport Report, ComputerEntry Computer);
internal sealed record AuditChange(int ObservationIndex, DateTime PreviousTime, string Kind, string Detail);

internal sealed class AuditHistory
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public Dictionary<string, List<ScanObservation>> Computers { get; } = new(Names);
    public List<string> SkippedReports { get; } = [];
    public int ReportCount { get; private set; }
    public string Root { get; }

    public AuditHistory(string root)
    {
        Root = root;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint,
            MatchCasing = MatchCasing.CaseInsensitive
        };

        foreach (var path in Directory.EnumerateFiles(root, "Summary.csv", options))
        {
            try
            {
                var report = new AuditReport(path);
                var runName = Path.GetFileName(report.DirectoryPath).TrimStart('_');
                var hasRunTime = DateTime.TryParseExact(runName, "yyyy-MM-dd_HH-mm-ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var runTime);

                var observations = report.Computers.GroupBy(pc => pc.Name, Names).Select(group =>
                {
                    var pc = group.Last();
                    if (hasRunTime)
                        return new ScanObservation(runTime, report, pc);

                    var checkTime = pc.SummaryRow.Table.Columns.Contains("CheckTime")
                        ? Convert.ToString(pc.SummaryRow["CheckTime"])
                        : null;
                    if (!DateTime.TryParse(checkTime, CultureInfo.CurrentCulture, DateTimeStyles.None, out var time) &&
                        !DateTime.TryParse(checkTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                        throw new InvalidDataException("No usable scan timestamp in the folder name or CheckTime column.");

                    return new ScanObservation(time, report, pc);
                }).ToArray();

                foreach (var scan in observations)
                {
                    if (!Computers.TryGetValue(scan.Computer.Name, out var entries))
                    {
                        entries = [];
                        Computers.Add(scan.Computer.Name, entries);
                    }
                    entries.Add(scan);
                }

                ReportCount++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                SkippedReports.Add($"{path}{Environment.NewLine}{ex.Message}");
            }
        }

        foreach (var scans in Computers.Values)
            scans.Sort((left, right) =>
            {
                var timeOrder = left.Time.CompareTo(right.Time);
                return timeOrder == 0 ? Names.Compare(left.Report.DirectoryPath, right.Report.DirectoryPath) : timeOrder;
            });
    }

    public static string[] RecordedUsers(IEnumerable<ScanObservation> scans) =>
        scans.Select(scan => scan.Computer.RecordedUser)
            .Where(user => user.Length > 0)
            .Distinct(Names)
            .Order(Names)
            .ToArray();

    public static (List<AuditChange> Changes, string[] FolderNotes) Compare(IReadOnlyList<ScanObservation> scans)
    {
        var changes = new List<AuditChange>();
        var notes = new string[scans.Count];
        ScanObservation? previousScan = null;
        ScanObservation? previousFolderScan = null;
        Dictionary<string, FolderEntry>? previousFolders = null;

        for (var index = 0; index < scans.Count; index++)
        {
            var scan = scans[index];
            if (previousScan is not null &&
                previousScan.Computer.Status != "Unknown" && scan.Computer.Status != "Unknown" &&
                previousScan.Computer.Status != scan.Computer.Status)
            {
                changes.Add(new(index, previousScan.Time, "Status",
                    $"{previousScan.Computer.Status} → {scan.Computer.Status}"));
            }
            previousScan = scan;

            var folders = ReadFolders(scan, out var note);
            notes[index] = note;
            if (folders is null)
                continue;

            if (previousFolders is not null && previousFolderScan is not null)
            {
                foreach (var current in folders.Values)
                {
                    if (!previousFolders.TryGetValue(current.Path, out var previous))
                    {
                        changes.Add(new(index, previousFolderScan.Time, "Folder added", current.Path));
                        continue;
                    }

                    if (current.Created != previous.Created || current.LastWrite != previous.LastWrite)
                    {
                        var timestamps = new List<string>(2);
                        if (current.Created != previous.Created)
                            timestamps.Add($"Created {previous.Created} → {current.Created}");
                        if (current.LastWrite != previous.LastWrite)
                            timestamps.Add($"Last write {previous.LastWrite} → {current.LastWrite}");
                        changes.Add(new(index, previousFolderScan.Time, "Folder timestamps changed",
                            $"{current.Path}  •  {string.Join("  •  ", timestamps)}"));
                    }
                }

                foreach (var path in previousFolders.Keys.Where(path => !folders.ContainsKey(path)))
                    changes.Add(new(index, previousFolderScan.Time, "Folder removed", path));
            }

            previousFolders = folders;
            previousFolderScan = scan;
        }

        return (changes, notes);
    }

    private sealed record FolderEntry(string Path, string Created, string LastWrite);

    private static Dictionary<string, FolderEntry>? ReadFolders(ScanObservation scan, out string note)
    {
        if (scan.Computer.Status != "Online")
        {
            note = "Folder inventory unavailable for this scan.";
            return null;
        }

        try
        {
            using var table = AuditReport.ReadCsv(scan.Report.ComputerFile(scan.Computer, "Folders.csv"));
            if (!table.Columns.Contains("FullPath") || !table.Columns.Contains("CreationTime") ||
                !table.Columns.Contains("LastWriteTime"))
                throw new InvalidDataException("Folders.csv is missing expected columns.");

            var folders = new Dictionary<string, FolderEntry>(Names);
            foreach (DataRow row in table.Rows)
            {
                var path = Convert.ToString(row["FullPath"]) ?? "";
                if (string.IsNullOrWhiteSpace(path) || !folders.TryAdd(path, new(path,
                    Convert.ToString(row["CreationTime"]) ?? "", Convert.ToString(row["LastWriteTime"]) ?? "")))
                    throw new InvalidDataException("Folders.csv has a blank or repeated path.");
            }

            note = $"{folders.Count:N0} top-level folders captured";
            return folders;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            note = "No Folders.csv was produced for this scan.";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            note = $"Could not use Folders.csv. {ex.Message}";
            return null;
        }
    }
}
