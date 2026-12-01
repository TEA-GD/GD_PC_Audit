using System.Data;

namespace GdPcAudit;

internal sealed class AuditForm : Form
{
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "Search PC names", AccessibleName = "Search PC names", Margin = new Padding(0, 0, 0, 8) };
    private readonly ComboBox filter = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filter by scan status", Margin = new Padding(0, 0, 0, 8) };
    private readonly ListView computers = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, AccessibleName = "Computers", Margin = Padding.Empty };
    private readonly TabControl details = new() { Dock = DockStyle.Fill };
    private readonly Label title = new() { Dock = DockStyle.Top, Height = 38, Text = "Open an audit report to begin", AutoEllipsis = true };
    private readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private AuditReport? report;

    public AuditForm()
    {
        Text = "GD PC Audit";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(1180, 760);
        MinimumSize = new Size(820, 500);
        StartPosition = FormStartPosition.CenterScreen;

        var open = new ToolStripButton("Open Summary.csv");
        open.Click += (_, _) => OpenReport();
        var history = new ToolStripButton("Open Audit History");
        history.Click += (_, _) =>
        {
            using var window = new HistoryForm();
            window.ShowDialog(this);
            if (window.SelectedSnapshot is { } scan)
            {
                report = scan.Report;
                search.Text = "";
                filter.SelectedIndex = 0;
                ShowReport();
                foreach (ListViewItem item in computers.Items)
                {
                    if (!string.Equals(item.Text, scan.Computer.Name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                    break;
                }
            }
        };
        var analyzer = new ToolStripButton("Process Analyzer");
        analyzer.Click += (_, _) =>
        {
            using var window = new ProcessAnalyzerForm(
                report is null ? null : Path.GetDirectoryName(report.DirectoryPath));
            window.ShowDialog(this);
        };
        var toolbar = new ToolStrip(open, history, analyzer) { GripStyle = ToolStripGripStyle.Hidden };
        var footer = new StatusStrip();
        footer.Items.Add(status);

        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1100, 680), SplitterDistance = 278, Panel1MinSize = 220, Panel2MinSize = 420 };
        split.Panel1.Padding = new Padding(14);
        split.Panel2.Padding = new Padding(14, 12, 14, 14);

        var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.Controls.Add(search, 0, 0);
        sidebar.Controls.Add(filter, 0, 1);
        sidebar.Controls.Add(computers, 0, 2);
        computers.Columns.Add("PC name", 145);
        computers.Columns.Add("Scan status", 96);
        computers.SizeChanged += (_, _) =>
            computers.Columns[0].Width = Math.Max(100, computers.ClientSize.Width - computers.Columns[1].Width - SystemInformation.VerticalScrollBarWidth);

        title.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
        split.Panel1.Controls.Add(sidebar);
        split.Panel2.Controls.Add(details);
        split.Panel2.Controls.Add(title);
        Controls.Add(split);
        Controls.Add(toolbar);
        Controls.Add(footer);

        filter.Items.AddRange(["All PCs", "Online", "Offline", "Unknown"]);
        filter.SelectedIndex = 0;
        search.TextChanged += (_, _) => RefreshComputerList();
        filter.SelectedIndexChanged += (_, _) => RefreshComputerList();
        computers.SelectedIndexChanged += (_, _) => ShowComputer();
    }

    private void OpenReport()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open the scan's Summary.csv",
            Filter = "CSV reports (*.csv)|*.csv",
            FileName = "Summary.csv"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            report = new AuditReport(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(this, ex.Message, "Could not open report", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        ShowReport();
    }

    private void ShowReport()
    {
        Text = $"GD PC Audit  |  {Path.GetFileName(report!.DirectoryPath)}";
        RefreshComputerList();
    }

    private void RefreshComputerList()
    {
        if (report is null)
            return;

        var selectedName = computers.SelectedItems.Count == 0 ? null : computers.SelectedItems[0].Text;
        var query = search.Text.Trim();
        var selectedFilter = filter.SelectedItem as string;
        computers.BeginUpdate();
        try
        {
            computers.Items.Clear();
            foreach (var pc in report.Computers)
            {
                if (!pc.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    (selectedFilter != "All PCs" && selectedFilter != pc.Status))
                    continue;

                var item = new ListViewItem([pc.Name, pc.Status]) { Tag = pc };
                computers.Items.Add(item);
            }

            var selected = computers.Items.Cast<ListViewItem>()
                .FirstOrDefault(item => string.Equals(item.Text, selectedName, StringComparison.OrdinalIgnoreCase));
            selected ??= computers.Items.Count > 0 ? computers.Items[0] : null;
            if (selected is not null)
            {
                selected.Selected = true;
                selected.Focused = true;
                selected.EnsureVisible();
            }
        }
        finally
        {
            computers.EndUpdate();
        }

        var online = report.Computers.Count(pc => pc.Status == "Online");
        var offline = report.Computers.Count(pc => pc.Status == "Offline");
        var unknown = report.Computers.Count - online - offline;
        status.Text = $"Showing {computers.Items.Count} of {report.Computers.Count} PCs  |  {online} online · {offline} offline · {unknown} unknown";
    }

    private void ShowComputer()
    {
        var previousTab = details.SelectedTab?.Text;
        while (details.TabPages.Count > 0)
            details.TabPages[0].Dispose();

        if (report is null || computers.SelectedItems.Count == 0 ||
            computers.SelectedItems[0].Tag is not ComputerEntry pc)
        {
            title.Text = report is null ? "Open an audit report to begin" : "No matching PCs";
            return;
        }

        title.Text = $"{pc.Name}  ·  {pc.Status} at scan time";
        AddCsvTab("Computer", report.ComputerFile(pc, "Computer.csv"), pc.SummaryRow);
        AddCsvTab("Folders", report.ComputerFile(pc, "Folders.csv"));
        AddCsvTab("Processes", report.ComputerFile(pc, "Processes.csv"));
        AddCsvTab("Warnings", report.ComputerFile(pc, "Warnings.csv"));
        AddTextTab("Warning text", report.ComputerFile(pc, "WARNING.txt"));
        AddCsvTab("Errors", report.ComputerFile(pc, "Errors.csv"));

        foreach (TabPage tab in details.TabPages)
        {
            if (tab.Text == previousTab)
            {
                details.SelectedTab = tab;
                break;
            }
        }
    }

    private void AddCsvTab(string caption, string path, DataRow? summaryRow = null)
    {
        var tab = new TabPage(caption) { Padding = new Padding(8) };
        details.TabPages.Add(tab);
        try
        {
            DataTable table;
            try
            {
                table = AuditReport.ReadCsv(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                if (summaryRow is null)
                {
                    ShowText(tab, $"{Path.GetFileName(path)} was not produced for this PC.");
                    return;
                }

                table = summaryRow.Table.Clone();
                table.ImportRow(summaryRow);
                tab.Controls.Add(new Label
                {
                    Text = "Computer.csv is missing. Showing the row from Summary.csv.",
                    Dock = DockStyle.Top,
                    Height = 26
                });
            }

            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                BackgroundColor = SystemColors.Window,
                DataSource = table
            };
            grid.Disposed += (_, _) => table.Dispose();

            var value = new TextBox
            {
                Dock = DockStyle.Bottom,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Height = 76,
                AccessibleName = "Full value of selected cell"
            };
            grid.CurrentCellChanged += (_, _) => value.Text = Convert.ToString(grid.CurrentCell?.Value) ?? "";
            tab.Controls.Add(grid);
            tab.Controls.Add(value);
            grid.SendToBack();
            value.Text = Convert.ToString(grid.CurrentCell?.Value) ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowText(tab, ex.Message);
        }
    }

    private void AddTextTab(string caption, string path)
    {
        var tab = new TabPage(caption) { Padding = new Padding(8) };
        details.TabPages.Add(tab);
        try
        {
            ShowText(tab, File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            ShowText(tab, $"{Path.GetFileName(path)} was not produced for this PC.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowText(tab, ex.Message);
        }
    }

    private static void ShowText(TabPage tab, string text)
    {
        tab.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            AccessibleName = tab.Text,
            Text = text
        });
    }
}
