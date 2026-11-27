# GD PC Audit

A C# Windows desktop viewer for the reports produced by the original PowerShell domain PC inventory script.

## Run on Windows

With the .NET 10 SDK installed, run this from the repository folder:

```powershell
dotnet run --project GD_PC_Audit.csproj
```

Choose **Open Summary.csv** and browse to a completed audit run, such as `C:\temp\T\audit\_2026-11-27_10-30-00\Summary.csv`. Keep the per-PC folders alongside that file.

Search by PC name, filter by scan status, and select a PC to see its computer information, folders, processes, warnings, warning text, and errors. Select a cell to see its full value below the table. Status comes from the script's ping result at scan time. Missing report files are shown as missing because the script creates some files only when it has rows to export.
