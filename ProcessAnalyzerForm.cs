namespace GdPcAudit;

internal sealed class ProcessAnalyzerForm : Form
{
    private readonly TextBox root = new() { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Audit folder" };
    private readonly TextBox processName = new() { Width = 190, PlaceholderText = "example.exe", AccessibleName = "Process name" };
    private readonly TextBox computerName = new() { Width = 128, PlaceholderText = "All PCs", AccessibleName = "PC name, optional" };
    private readonly DateTimePicker fromDate = new() { Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, Width = 122, AccessibleName = "From date" };
    private readonly DateTimePicker toDate = new() { Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, Width = 122, AccessibleName = "Through date" };
    private readonly Button browse = new() { Text = "Choose audit folder", AutoSize = true, Dock = DockStyle.Fill };
    private readonly Button search = new() { Text = "Search", AutoSize = true, Enabled = false };
    private readonly Button skipped = new() { Text = "Skipped files", AutoSize = true, Visible = false };
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoGenerateColumns = false, AccessibleName = "Process sightings"
    };
    private readonly TextBox detail = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
        AccessibleName = "Selected process sighting details"
    };
    private List<string> skippedFiles = [];

    public ProcessAnalyzerForm(string? initialRoot)
    {
        Text = "GD PC Audit | Process Analyzer";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(1100, 680);
        MinimumSize = new Size(790, 480);
        StartPosition = FormStartPosition.CenterParent;
        root.Text = initialRoot ?? "";

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var folder = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        folder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folder.Controls.Add(browse, 0, 0);
        folder.Controls.Add(root, 1, 0);
        layout.Controls.Add(folder, 0, 0);

        var fields = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        fields.Controls.Add(new Label { Text = "Process name", AutoSize = true, Margin = new Padding(3, 7, 3, 0) });
        fields.Controls.Add(processName);
        fields.Controls.Add(new Label { Text = "PC name", AutoSize = true, Margin = new Padding(8, 7, 3, 0) });
        fields.Controls.Add(computerName);
        fields.Controls.Add(new Label { Text = "From", AutoSize = true, Margin = new Padding(8, 7, 3, 0) });
        fields.Controls.Add(fromDate);
        fields.Controls.Add(new Label { Text = "Through", AutoSize = true, Margin = new Padding(8, 7, 3, 0) });
        fields.Controls.Add(toDate);
        fields.Controls.Add(search);
        layout.Controls.Add(fields, 0, 1);

        var summary = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        summary.Controls.Add(status, 0, 0);
        summary.Controls.Add(skipped, 1, 0);
        layout.Controls.Add(summary, 0, 2);
        AddColumn("Observed at (scan)", "Observed", 165);
        AddColumn("PC", "Computer", 125);
        AddColumn("Process", "Name", 145);
        AddColumn("Console user", "User", 180);
        AddColumn("PID", "Pid", 75);
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Executable path", DataPropertyName = "Path",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120
        });

        layout.Controls.Add(grid, 0, 3);
        layout.Controls.Add(detail, 0, 4);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "Times come from audit scans. The console user may differ from the process owner."
        }, 0, 5);
        Controls.Add(layout);

        AcceptButton = search;
        browse.Click += (_, _) => ChooseFolder();
        processName.TextChanged += (_, _) => UpdateSearchButton();
        search.Click += async (_, _) => await Search();
        skipped.Click += (_, _) => ShowSkippedFiles();
        grid.SelectionChanged += (_, _) => ShowResult();
        UpdateSearchButton();
    }

    private void AddColumn(string title, string property, int width) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, DataPropertyName = property, Width = width
        });

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select the parent folder containing your audit runs",
            UseDescriptionForTitle = true, ShowNewFolderButton = false, SelectedPath = root.Text
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            root.Text = dialog.SelectedPath;
            UpdateSearchButton();
        }
    }

    private void UpdateSearchButton() => search.Enabled =
        browse.Enabled && root.Text.Length > 0 && !string.IsNullOrWhiteSpace(processName.Text);

    private async Task Search()
    {
        DateTime? from = fromDate.Checked ? fromDate.Value.Date : null;
        DateTime? to = toDate.Checked ? toDate.Value.Date : null;
        if (from > to)
        {
            status.Text = "The start date must be on or before the end date.";
            return;
        }

        var directory = root.Text;
        var name = processName.Text.Trim();
        var pc = computerName.Text.Trim();
        browse.Enabled = false;
        processName.Enabled = false;
        computerName.Enabled = false;
        fromDate.Enabled = false;
        toDate.Enabled = false;
        UpdateSearchButton();
        grid.DataSource = null;
        skipped.Visible = false;
        status.Text = "Searching saved process inventories…";

        try
        {
            var result = await Task.Run(() => ProcessSearch.Find(new AuditHistory(directory), name, from, to, pc));
            if (IsDisposed)
                return;

            grid.DataSource = result.Hits.Select(hit => new ProcessRow(hit)).ToArray();
            skippedFiles = result.SkippedFiles;
            skipped.Visible = skippedFiles.Count > 0;
            var pcs = result.Hits.Select(hit => hit.Scan.Computer.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            var scope = pc.Length > 0 ? $"{pc}  •  " : "";
            status.Text = $"{scope}{result.Hits.Count:N0} sightings on {pcs:N0} PCs  •  {result.ReadInventories:N0} inventories read  •  {result.MissingInventories:N0} missing";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!IsDisposed)
                status.Text = $"Could not search audit folder. {ex.Message}";
        }
        finally
        {
            if (!IsDisposed)
            {
                browse.Enabled = true;
                processName.Enabled = true;
                computerName.Enabled = true;
                fromDate.Enabled = true;
                toDate.Enabled = true;
                UpdateSearchButton();
            }
        }
    }

    private void ShowResult()
    {
        if (grid.CurrentRow?.DataBoundItem is not ProcessRow row)
        {
            detail.Clear();
            return;
        }

        var hit = row.Hit;
        detail.Text = string.Join(Environment.NewLine,
            $"Process: {hit.Name}    PID: {hit.Pid}    Parent PID: {hit.ParentPid}",
            $"Path: {hit.Path}", $"Command line: {hit.CommandLine}", $"Audit run: {hit.Scan.Report.DirectoryPath}");
    }

    private void ShowSkippedFiles()
    {
        using var dialog = new Form { Text = "Skipped files", Size = new Size(750, 400), StartPosition = FormStartPosition.CenterParent };
        dialog.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = string.Join(Environment.NewLine + Environment.NewLine, skippedFiles)
        });
        dialog.ShowDialog(this);
    }

    private sealed record ProcessRow(ProcessHit Hit)
    {
        public string Observed => $"{Hit.Scan.Time:yyyy-MM-dd HH:mm:ss}";
        public string Computer => Hit.Scan.Computer.Name;
        public string Name => Hit.Name;
        public string User => Hit.ConsoleUser.Length > 0 ? Hit.ConsoleUser : "Unrecorded";
        public string Pid => Hit.Pid;
        public string Path => Hit.Path;
    }
}
