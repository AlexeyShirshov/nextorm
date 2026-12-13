namespace NextORM.LINQPad;

/// <summary>
/// Minimal Windows Forms connection dialog: SQLite is the only provider in this increment, so
/// the dialog collects the database file (typed or browsed) and shows the connection string
/// that will be stored in the LINQPad connection.
/// </summary>
internal sealed class NextormConnectionDialog : Form
{
    private readonly TextBox _fileTextBox = new();
    private readonly TextBox _connectionStringTextBox = new();

    internal NextormConnectionDialog(string databaseFile)
    {
        Text = "Nextorm connection (SQLite)";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new System.Drawing.Size(560, 170);

        var providerLabel = new Label { Text = "Provider:", Location = new System.Drawing.Point(12, 15), AutoSize = true };
        var providerValue = new Label { Text = "SQLite", Location = new System.Drawing.Point(130, 15), AutoSize = true };

        var fileLabel = new Label { Text = "Database file:", Location = new System.Drawing.Point(12, 48), AutoSize = true };
        _fileTextBox.Text = databaseFile;
        _fileTextBox.Location = new System.Drawing.Point(130, 45);
        _fileTextBox.Size = new System.Drawing.Size(320, 23);
        _fileTextBox.TextChanged += (_, _) => UpdateConnectionStringPreview();
        var browseButton = new Button { Text = "Browse...", Location = new System.Drawing.Point(458, 44), Size = new System.Drawing.Size(90, 25) };
        browseButton.Click += OnBrowse;

        var previewLabel = new Label { Text = "Connection string:", Location = new System.Drawing.Point(12, 82), AutoSize = true };
        _connectionStringTextBox.Location = new System.Drawing.Point(130, 79);
        _connectionStringTextBox.Size = new System.Drawing.Size(418, 23);
        _connectionStringTextBox.ReadOnly = true;

        var okButton = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new System.Drawing.Point(392, 120), Size = new System.Drawing.Size(75, 28) };
        okButton.Click += OnOk;
        var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new System.Drawing.Point(473, 120), Size = new System.Drawing.Size(75, 28) };

        AcceptButton = okButton;
        CancelButton = cancelButton;
        Controls.AddRange([providerLabel, providerValue, fileLabel, _fileTextBox, browseButton, previewLabel, _connectionStringTextBox, okButton, cancelButton]);
        UpdateConnectionStringPreview();
    }

    internal string DatabaseFile => _fileTextBox.Text.Trim();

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

    private void OnOk(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DatabaseFile))
        {
            MessageBox.Show(this, "Choose a SQLite database file first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(DatabaseFile));
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            MessageBox.Show(this, $"The folder '{directory}' does not exist.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
        }
    }

    private void UpdateConnectionStringPreview()
    {
        _connectionStringTextBox.Text = string.IsNullOrWhiteSpace(DatabaseFile)
            ? string.Empty
            : NextormConnectionConfig.ForPath(DatabaseFile).ConnectionString;
    }
}
