using Microsoft.Data.Sqlite;

namespace NextORM.LINQPad;

/// <summary>
/// Windows Forms connection dialog: SQLite is the only provider in this increment, so
/// the dialog collects the database file (typed or browsed), the access mode
/// (open existing / read-only / create if missing), and the SQL-tab opt-in, and shows
/// the connection string that will be stored in the LINQPad connection. A saved
/// configuration seeds every control, so editing a connection never silently widens
/// its restriction or drops its opt-in. Layout is docked/table-based (no absolute
/// positioning) so the dialog stays usable under the host's high-DPI awareness.
/// </summary>
internal sealed class NextormConnectionDialog : Form
{
    private readonly TextBox _fileTextBox = new();
    private readonly TextBox _connectionStringTextBox = new();
    private readonly ComboBox _modeComboBox = new();
    private readonly CheckBox _showParameterValuesCheckBox = new();

    internal NextormConnectionDialog(NextormConnectionConfig? current)
    {
        Text = "Nextorm connection (SQLite)";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new System.Drawing.Size(640, 240);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5,
            Padding = new Padding(12),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var providerLabel = new Label { Text = "Provider:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        var providerValue = new Label { Text = "SQLite", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        layout.Controls.Add(providerLabel, 0, 0);
        layout.Controls.Add(providerValue, 1, 0);

        var fileLabel = new Label { Text = "Database file:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _fileTextBox.Text = current?.DatabaseFile ?? string.Empty;
        _fileTextBox.Dock = DockStyle.Fill;
        _fileTextBox.TextChanged += (_, _) => UpdateConnectionStringPreview();
        var browseButton = new Button { Text = "Browse...", AutoSize = true };
        browseButton.Click += OnBrowse;
        layout.Controls.Add(fileLabel, 0, 1);
        layout.Controls.Add(_fileTextBox, 1, 1);
        layout.Controls.Add(browseButton, 2, 1);

        var modeLabel = new Label { Text = "Access mode:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _modeComboBox.Dock = DockStyle.Fill;
        _modeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _modeComboBox.Items.AddRange(
        [
            "ReadWrite — open existing database",
            "ReadOnly — open read-only",
            "ReadWriteCreate — create if missing",
        ]);
        _modeComboBox.SelectedIndex = (current?.OpenMode ?? SqliteOpenMode.ReadWrite) switch
        {
            SqliteOpenMode.ReadOnly => 1,
            SqliteOpenMode.ReadWriteCreate => 2,
            SqliteOpenMode.Memory => 0,
            _ => 0,
        };
        _modeComboBox.SelectedIndexChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(modeLabel, 0, 2);
        layout.Controls.Add(_modeComboBox, 1, 2);

        var previewLabel = new Label { Text = "Connection string:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _connectionStringTextBox.Dock = DockStyle.Fill;
        _connectionStringTextBox.ReadOnly = true;
        layout.Controls.Add(previewLabel, 0, 3);
        layout.Controls.Add(_connectionStringTextBox, 1, 3);

        _showParameterValuesCheckBox.Text = "Show raw parameter values in the SQL tab (may expose sensitive values)";
        _showParameterValuesCheckBox.AutoSize = true;
        _showParameterValuesCheckBox.Dock = DockStyle.Fill;
        _showParameterValuesCheckBox.Checked = current?.ShowParameterValues ?? false;
        _showParameterValuesCheckBox.CheckedChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(_showParameterValuesCheckBox, 1, 4);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 0, 12, 12),
            WrapContents = false,
        };
        var okButton = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new System.Drawing.Size(90, 28) };
        okButton.Click += OnOk;
        var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new System.Drawing.Size(90, 28) };
        var testButton = new Button { Text = "Test connection", AutoSize = true, MinimumSize = new System.Drawing.Size(130, 28) };
        testButton.Click += OnTestConnection;
        buttons.Controls.Add(okButton);
        buttons.Controls.Add(cancelButton);
        buttons.Controls.Add(testButton);

        AcceptButton = okButton;
        CancelButton = cancelButton;
        Controls.Add(layout);
        Controls.Add(buttons);
        UpdateConnectionStringPreview();
    }

    internal string DatabaseFile => _fileTextBox.Text.Trim();

    /// <summary>The access mode selected in the dialog.</summary>
    internal SqliteOpenMode SelectedMode => _modeComboBox.SelectedIndex switch
    {
        1 => SqliteOpenMode.ReadOnly,
        2 => SqliteOpenMode.ReadWriteCreate,
        _ => SqliteOpenMode.ReadWrite,
    };

    /// <summary>The configuration exactly as chosen in the dialog (mode and opt-in preserved).</summary>
    internal NextormConnectionConfig Config => NextormConnectionConfig.ForPath(DatabaseFile, SelectedMode, _showParameterValuesCheckBox.Checked);

    private void OnBrowse(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose SQLite database file",
            Filter = "SQLite database (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog() == DialogResult.OK)
            _fileTextBox.Text = dialog.FileName;
    }

    private void OnTestConnection(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DatabaseFile))
        {
            MessageBox.Show(this, "Choose a SQLite database file first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var (succeeded, summary) = NextormDriverSupport.TestConnection(Config);
        MessageBox.Show(
            this,
            succeeded
                ? $"Connection succeeded: opened '{DatabaseFile}'."
                : $"Connection failed: {summary}. Check the file path and access mode, then try again.",
            "Nextorm connection",
            MessageBoxButtons.OK,
            succeeded ? MessageBoxIcon.Information : MessageBoxIcon.Error);
    }

    private void OnOk(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DatabaseFile))
        {
            MessageBox.Show(this, "Choose a SQLite database file first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        var fullPath = Path.GetFullPath(DatabaseFile);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            MessageBox.Show(this, $"The folder '{directory}' does not exist.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        if (SelectedMode != SqliteOpenMode.ReadWriteCreate && !File.Exists(fullPath))
        {
            MessageBox.Show(
                this,
                $"The database file '{fullPath}' does not exist. Choose an existing database file, or select 'ReadWriteCreate' to create it.",
                "Nextorm connection",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
        }
    }

    private void UpdateConnectionStringPreview()
    {
        if (string.IsNullOrWhiteSpace(DatabaseFile))
        {
            _connectionStringTextBox.Text = string.Empty;
            return;
        }

        try
        {
            _connectionStringTextBox.Text = Config.ConnectionString;
        }
        catch (ArgumentException)
        {
            _connectionStringTextBox.Text = string.Empty;
        }
    }
}
