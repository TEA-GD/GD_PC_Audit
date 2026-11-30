namespace GdPcAudit;

internal sealed class HistoryForm : Form
{
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "Search PC names", AccessibleName = "Search PC names" };
    private readonly ListBox computers = new() { Dock = DockStyle.Fill, AccessibleName = "Computers with scan history" };
    private readonly Label heading = new() { Dock = DockStyle.Fill, Text = "Open the folder containing your audit runs", AutoEllipsis = true };
    private readonly FlowLayoutPanel timeline = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false, AccessibleName = "Chronological scan timeline"
    };
    private readonly Label selected = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Button openSnapshot = new() { Text = "Open selected scan", AutoSize = true, Enabled = false };
    private readonly ListView changes = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
        HideSelection = false, AccessibleName = "Observed changes"
    };
    private readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripButton skipped = new("Skipped reports") { Visible = false };
    private AuditHistory? history;
    private List<ScanObservation>? scans;
    private string[] folderNotes = [];
    private int selectionVersion;
    private int scanIndex = -1;

    public ScanObservation? SelectedSnapshot { get; private set; }

    public HistoryForm()
    {
        Text = "GD PC Audit | History";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(1180, 760);
        MinimumSize = new Size(840, 520);
        StartPosition = FormStartPosition.CenterParent;

        var open = new ToolStripButton("Open audit folder");
        open.Click += async (_, _) => await OpenHistory(open);
        skipped.Click += (_, _) => ShowSkippedReports();
        var toolbar = new ToolStrip(open, skipped) { GripStyle = ToolStripGripStyle.Hidden };
        var footer = new StatusStrip();
        footer.Items.Add(status);

        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1100, 680), SplitterDistance = 235, Panel1MinSize = 185, Panel2MinSize = 555 };
        split.Panel1.Padding = new Padding(12);
        split.Panel2.Padding = new Padding(12);
        var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.Controls.Add(search, 0, 0);
        sidebar.Controls.Add(computers, 0, 1);
        split.Panel1.Controls.Add(sidebar);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        heading.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
        body.Controls.Add(heading, 0, 0);
        body.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Text = "Scan timeline  •  One point per recorded scan",
            ForeColor = SystemColors.GrayText
        }, 0, 1);
        body.Controls.Add(timeline, 0, 2);

        var selectionRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        selectionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        selectionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selected.TextAlign = ContentAlignment.MiddleLeft;
        selectionRow.Controls.Add(selected, 0, 0);
        selectionRow.Controls.Add(openSnapshot, 1, 0);
        body.Controls.Add(selectionRow, 0, 3);

        body.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Text = "Observed changes  •  Select a row to jump to its scan"
        }, 0, 4);
        changes.Columns.Add("Observed at", 145);
        changes.Columns.Add("Compared with", 145);
        changes.Columns.Add("Change", 155);
        changes.Columns.Add("Details", 600);
        body.Controls.Add(changes, 0, 5);
        split.Panel2.Controls.Add(body);

        Controls.Add(split);
        Controls.Add(toolbar);
        Controls.Add(footer);
        search.TextChanged += (_, _) => RefreshComputers();
        computers.SelectedIndexChanged += async (_, _) => await ShowComputer();
        changes.SelectedIndexChanged += (_, _) =>
        {
            if (changes.SelectedItems.Count > 0 && changes.SelectedItems[0].Tag is int index)
                SelectScan(index);
        };
        openSnapshot.Click += (_, _) =>
        {
            if (scans is not null && scanIndex >= 0)
            {
                SelectedSnapshot = scans[scanIndex];
                Close();
            }
        };
    }

    private async Task OpenHistory(ToolStripButton open)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select the parent folder of your audit runs",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
            SelectedPath = history?.Root ?? ""
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        open.Enabled = false;
        status.Text = "Reading audit summaries…";
        try
        {
            var loaded = await Task.Run(() => new AuditHistory(dialog.SelectedPath));
            if (IsDisposed)
                return;

            history = loaded;
            skipped.Visible = loaded.SkippedReports.Count > 0;
            RefreshComputers();
            status.Text = loaded.ReportCount == 0
                ? "No usable Summary.csv files found."
                : $"{loaded.ReportCount:N0} audit runs  |  {loaded.Computers.Count:N0} PCs  |  {dialog.SelectedPath}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!IsDisposed)
                status.Text = $"Could not open audit folder. {ex.Message}";
        }
        finally
        {
            if (!IsDisposed)
                open.Enabled = true;
        }
    }

    private void RefreshComputers()
    {
        if (history is null)
            return;

        var previous = computers.SelectedItem as string;
        var query = search.Text.Trim();
        computers.BeginUpdate();
        try
        {
            computers.Items.Clear();
            foreach (var name in history.Computers.Keys.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
                    computers.Items.Add(name);
            }

            if (previous is not null && computers.Items.Contains(previous))
                computers.SelectedItem = previous;
            else if (computers.Items.Count > 0)
                computers.SelectedIndex = 0;
            else
                _ = ShowComputer();
        }
        finally
        {
            computers.EndUpdate();
        }
    }

    private async Task ShowComputer()
    {
        var version = ++selectionVersion;
        while (timeline.Controls.Count > 0)
            timeline.Controls[0].Dispose();
        changes.Items.Clear();
        scanIndex = -1;
        openSnapshot.Enabled = false;

        if (history is null || computers.SelectedItem is not string name)
        {
            scans = null;
            heading.Text = "No matching PCs";
            selected.Text = "";
            return;
        }

        var entries = history.Computers[name];
        scans = entries;
        heading.Text = $"{name}  ·  {entries.Count:N0} scans";
        selected.Text = "Comparing folder inventories…";

        var comparison = await Task.Run(() => AuditHistory.Compare(entries));
        if (IsDisposed || version != selectionVersion)
            return;

        folderNotes = comparison.FolderNotes;
        timeline.SuspendLayout();
        for (var index = 0; index < entries.Count; index++)
        {
            var scan = entries[index];
            var point = new Button
            {
                Size = new Size(120, 76),
                Margin = new Padding(3, 3, 3, 0),
                Text = $"●  {scan.Computer.Status}{Environment.NewLine}{scan.Time:yyyy-MM-dd}{Environment.NewLine}{scan.Time:HH:mm:ss}",
                ForeColor = scan.Computer.Status switch
                {
                    "Online" => Color.DarkGreen,
                    "Offline" => Color.Firebrick,
                    _ => SystemColors.GrayText
                },
                AccessibleName = $"{scan.Time:yyyy-MM-dd HH:mm:ss}, {scan.Computer.Status}",
                Tag = index
            };
            point.Click += (_, _) => SelectScan((int)point.Tag!);
            timeline.Controls.Add(point);
        }
        timeline.ResumeLayout();

        changes.BeginUpdate();
        foreach (var change in comparison.Changes.AsEnumerable().Reverse())
        {
            var time = entries[change.ObservationIndex].Time;
            changes.Items.Add(new ListViewItem(
                [$"{time:yyyy-MM-dd HH:mm:ss}", $"{change.PreviousTime:yyyy-MM-dd HH:mm:ss}", change.Kind, change.Detail])
            {
                Tag = change.ObservationIndex,
                ToolTipText = change.Detail
            });
        }
        changes.ShowItemToolTips = true;
        changes.EndUpdate();
        SelectScan(entries.Count - 1);
    }

    private void SelectScan(int index)
    {
        if (scans is null || index < 0 || index >= timeline.Controls.Count)
            return;

        if (scanIndex >= 0)
            timeline.Controls[scanIndex].BackColor = SystemColors.Control;
        scanIndex = index;
        var point = timeline.Controls[index];
        point.BackColor = SystemColors.GradientActiveCaption;
        timeline.ScrollControlIntoView(point);
        var scan = scans[index];
        selected.Text = $"{scan.Time:yyyy-MM-dd HH:mm:ss}  ·  {scan.Computer.Status}  ·  {folderNotes[index]}";
        openSnapshot.Enabled = true;
    }

    private void ShowSkippedReports()
    {
        if (history is null)
            return;

        using var dialog = new Form { Text = "Skipped reports", Size = new Size(760, 400), StartPosition = FormStartPosition.CenterParent };
        dialog.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = string.Join(Environment.NewLine + Environment.NewLine, history.SkippedReports)
        });
        dialog.ShowDialog(this);
    }
}
