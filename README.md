# GD PC Audit

A C# Windows desktop viewer for the reports produced by the original PowerShell domain PC inventory script.

## Run on Windows

With the .NET 10 SDK installed, run this from the repository folder:

```powershell
dotnet run --project GD_PC_Audit.csproj
```

Choose **Open Summary.csv** and browse to a completed audit run, such as `C:\temp\T\audit\_2026-11-27_10-30-00\Summary.csv`. Keep the per-PC folders alongside that file.

Search by PC name, filter by scan status, and select a PC to see its computer information, folders, processes, warnings, warning text, and errors. Select a cell to see its full value below the table. Status comes from the script's ping result at scan time. Missing report files are shown as missing because the script creates some files only when it has rows to export.

## Compare audit runs

Choose **Open Audit History → Open audit folder** and select the parent folder containing your audit runs. The app looks for `Summary.csv` in that folder and its subfolders. Keep each run's PC folders beside its summary.

Select a PC to see its recorded online and offline scans. Each point opens a scan selection. **Open selected scan** shows the original reports for that PC. The changes list shows ping-status transitions and top-level `C:\` folders added, removed, or with changed creation or last-write timestamps. Each row gives the scan where the change was observed and the earlier scan used for comparison.

The timeline uses the original timestamped audit folder name, or the PC's `CheckTime` when the folder has been renamed. Changes are observed between snapshots. Missing folder inventories are skipped for folder comparisons.

**User at selected scan** shows the account from that scan's `ActiveUser` field. **Users across loaded scans** lists distinct accounts recorded for the PC across the loaded reports, preserving local and domain account prefixes. The original script captures the console user at scan time, so this history covers recorded snapshots.

## Find where a process was running

Open **Process Analyzer**, choose the parent audit folder, and enter a process name such as `notepad.exe` or `notepad`. Enter an exact PC name to search that PC, or leave it blank to search all PCs. Check the date boxes to limit the search. Results show the PC, scan time, recorded console user, PID, and executable path. Select a result to read the full command line and see the audit run it came from.

Each result is a sighting in an existing `Processes.csv`. The original script samples running processes and records the console user. Launch events, launch times, and process owners require separate logging.
