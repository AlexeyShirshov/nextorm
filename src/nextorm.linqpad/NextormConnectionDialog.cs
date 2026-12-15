using Microsoft.Data.Sqlite;

namespace NextORM.LINQPad;

/// <summary>
/// Windows Forms connection dialog. The user selects the provider (SQLite, PostgreSQL,
/// SQL Server, MySQL, MariaDB or ClickHouse); SQLite collects the database file (typed or
/// browsed) and the access mode (open existing / read-only / create if missing), while the
/// server providers collect the full connection string — PostgreSQL and SQL Server also
/// collect the schema to map (the MySQL-family and ClickHouse catalogs are scoped by the
/// database named in their connection string). All providers share the SQL-tab opt-in. A
/// saved configuration seeds every control, so editing a connection never silently widens
/// its restriction or drops its opt-in. Layout is docked/table-based (no absolute
/// positioning) so the dialog stays usable under the host's high-DPI awareness.
/// </summary>
internal sealed class NextormConnectionDialog : Form
{
    private readonly ComboBox _providerComboBox = new();
    private readonly TextBox _fileTextBox = new();
    private readonly Button _browseButton = new() { Text = "Browse...", AutoSize = true };
    private readonly ComboBox _modeComboBox = new();
    private readonly Label _serverLabel = new();
    private readonly TextBox _serverConnectionStringTextBox = new();
    private readonly Label _schemaLabel = new();
    private readonly TextBox _schemaTextBox = new();
    private readonly TextBox _connectionStringTextBox = new();
    private readonly CheckBox _showParameterValuesCheckBox = new();

    internal NextormConnectionDialog(NextormConnectionConfig? current)
    {
        Text = "Nextorm connection";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new System.Drawing.Size(640, 320);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 7,
            Padding = new Padding(12),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var i = 0; i < 7; i++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var providerLabel = new Label { Text = "Provider:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _providerComboBox.Dock = DockStyle.Fill;
        _providerComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _providerComboBox.Items.AddRange(["SQLite", "PostgreSQL", "SQL Server", "MySQL", "MariaDB", "ClickHouse"]);
        _providerComboBox.SelectedIndex = ProviderIndexFor(current);
        _providerComboBox.SelectedIndexChanged += (_, _) => OnProviderChanged();
        layout.Controls.Add(providerLabel, 0, 0);
        layout.Controls.Add(_providerComboBox, 1, 0);

        var fileLabel = new Label { Text = "Database file:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _fileTextBox.Text = current is { Provider: NextormConnectionConfig.SqliteProvider } ? current.DatabaseFile : string.Empty;
        _fileTextBox.Dock = DockStyle.Fill;
        _fileTextBox.TextChanged += (_, _) => UpdateConnectionStringPreview();
        _browseButton.Click += OnBrowse;
        layout.Controls.Add(fileLabel, 0, 1);
        layout.Controls.Add(_fileTextBox, 1, 1);
        layout.Controls.Add(_browseButton, 2, 1);

        var modeLabel = new Label { Text = "Access mode:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _modeComboBox.Dock = DockStyle.Fill;
        _modeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _modeComboBox.Items.AddRange(
        [
            "ReadWrite — open existing database",
            "ReadOnly — open read-only",
            "ReadWriteCreate — create if missing",
        ]);
        _modeComboBox.SelectedIndex = (current is { Provider: NextormConnectionConfig.SqliteProvider } ? current.OpenMode : SqliteOpenMode.ReadWrite) switch
        {
            SqliteOpenMode.ReadOnly => 1,
            SqliteOpenMode.ReadWriteCreate => 2,
            SqliteOpenMode.Memory => 0,
            _ => 0,
        };
        _modeComboBox.SelectedIndexChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(modeLabel, 0, 2);
        layout.Controls.Add(_modeComboBox, 1, 2);

        _serverLabel.Text = "Connection string:";
        _serverLabel.AutoSize = true;
        _serverLabel.Dock = DockStyle.Fill;
        _serverLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        _serverConnectionStringTextBox.Text = current is not null && current.Provider != NextormConnectionConfig.SqliteProvider ? current.ConnectionString : string.Empty;
        _serverConnectionStringTextBox.Dock = DockStyle.Fill;
        _serverConnectionStringTextBox.TextChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(_serverLabel, 0, 3);
        layout.Controls.Add(_serverConnectionStringTextBox, 1, 3);

        _schemaLabel.Text = "Schema:";
        _schemaLabel.AutoSize = true;
        _schemaLabel.Dock = DockStyle.Fill;
        _schemaLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        _schemaTextBox.Text = current is { Provider: NextormConnectionConfig.PostgresProvider or NextormConnectionConfig.SqlServerProvider }
            ? current.Schema
            : DefaultSchemaForIndex(_providerComboBox.SelectedIndex);
        _schemaTextBox.Dock = DockStyle.Fill;
        _schemaTextBox.TextChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(_schemaLabel, 0, 4);
        layout.Controls.Add(_schemaTextBox, 1, 4);

        var previewLabel = new Label { Text = "Connection string:", AutoSize = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        _connectionStringTextBox.Dock = DockStyle.Fill;
        _connectionStringTextBox.ReadOnly = true;
        layout.Controls.Add(previewLabel, 0, 5);
        layout.Controls.Add(_connectionStringTextBox, 1, 5);

        _showParameterValuesCheckBox.Text = "Show raw parameter values in the SQL tab (may expose sensitive values)";
        _showParameterValuesCheckBox.AutoSize = true;
        _showParameterValuesCheckBox.Dock = DockStyle.Fill;
        _showParameterValuesCheckBox.Checked = current?.ShowParameterValues ?? false;
        _showParameterValuesCheckBox.CheckedChanged += (_, _) => UpdateConnectionStringPreview();
        layout.Controls.Add(_showParameterValuesCheckBox, 1, 6);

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
        OnProviderChanged();
    }

    private int SelectedProviderIndex => _providerComboBox.SelectedIndex;

    internal bool IsServerSelected => SelectedProviderIndex != 0;

    private bool IsSchemaSelected => SelectedProviderIndex is 1 or 2;

    private string SelectedDisplayName => DisplayNameForIndex(SelectedProviderIndex);

    internal string DatabaseFile => _fileTextBox.Text.Trim();

    internal string ServerConnectionString => _serverConnectionStringTextBox.Text.Trim();

    internal string Schema => string.IsNullOrWhiteSpace(_schemaTextBox.Text)
        ? DefaultSchemaForIndex(SelectedProviderIndex)
        : _schemaTextBox.Text.Trim();

    /// <summary>The access mode selected in the dialog (SQLite only).</summary>
    internal SqliteOpenMode SelectedMode => _modeComboBox.SelectedIndex switch
    {
        1 => SqliteOpenMode.ReadOnly,
        2 => SqliteOpenMode.ReadWriteCreate,
        _ => SqliteOpenMode.ReadWrite,
    };

    /// <summary>The configuration exactly as chosen in the dialog (mode/schema and opt-in preserved).</summary>
    internal NextormConnectionConfig Config => SelectedProviderIndex switch
    {
        1 => NextormConnectionConfig.ForPostgres(ServerConnectionString, Schema, _showParameterValuesCheckBox.Checked),
        2 => NextormConnectionConfig.ForSqlServer(ServerConnectionString, Schema, _showParameterValuesCheckBox.Checked),
        3 => NextormConnectionConfig.ForMySql(ServerConnectionString, _showParameterValuesCheckBox.Checked),
        4 => NextormConnectionConfig.ForMariaDb(ServerConnectionString, _showParameterValuesCheckBox.Checked),
        5 => NextormConnectionConfig.ForClickHouse(ServerConnectionString, _showParameterValuesCheckBox.Checked),
        _ => NextormConnectionConfig.ForPath(DatabaseFile, SelectedMode, _showParameterValuesCheckBox.Checked),
    };

    private static int ProviderIndexFor(NextormConnectionConfig? current) => current?.Provider switch
    {
        NextormConnectionConfig.PostgresProvider => 1,
        NextormConnectionConfig.SqlServerProvider => 2,
        NextormConnectionConfig.MySqlProvider => 3,
        NextormConnectionConfig.MariaDbProvider => 4,
        NextormConnectionConfig.ClickHouseProvider => 5,
        _ => 0,
    };

    private static string DisplayNameForIndex(int index) => index switch
    {
        1 => "PostgreSQL",
        2 => "SQL Server",
        3 => "MySQL",
        4 => "MariaDB",
        5 => "ClickHouse",
        _ => "SQLite",
    };

    private static string PlaceholderForIndex(int index) => index switch
    {
        1 => "Host=localhost;Port=5432;Database=mydb;Username=user;Password=...",
        2 => "Server=localhost;Database=mydb;User Id=sa;Password=...;TrustServerCertificate=True",
        3 or 4 => "Server=localhost;Database=mydb;User ID=user;Password=...",
        5 => "Host=localhost;Port=8123;Database=default;Username=default;Password=...",
        _ => string.Empty,
    };

    private static string DefaultSchemaForIndex(int index) => index switch
    {
        2 => NextormConnectionConfig.DefaultSqlServerSchema,
        _ => NextormConnectionConfig.DefaultPostgresSchema,
    };

    private void OnProviderChanged()
    {
        _fileTextBox.Enabled = !IsServerSelected;
        _browseButton.Enabled = !IsServerSelected;
        _modeComboBox.Enabled = !IsServerSelected;
        _serverConnectionStringTextBox.Enabled = IsServerSelected;
        _serverConnectionStringTextBox.PlaceholderText = PlaceholderForIndex(SelectedProviderIndex);
        _serverLabel.Text = $"{SelectedDisplayName} connection string:";
        _schemaLabel.Visible = IsSchemaSelected;
        _schemaTextBox.Visible = IsSchemaSelected;
        UpdateConnectionStringPreview();
    }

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
        if (IsServerSelected && string.IsNullOrWhiteSpace(ServerConnectionString))
        {
            MessageBox.Show(this, $"Enter a {SelectedDisplayName} connection string first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!IsServerSelected && string.IsNullOrWhiteSpace(DatabaseFile))
        {
            MessageBox.Show(this, "Choose a SQLite database file first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        NextormConnectionConfig config;
        try
        {
            config = Config;
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(
                this,
                $"Connection string is not valid: {NextormDriverSupport.FormatConfigurationError(ex)}",
                "Nextorm connection",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var (succeeded, summary) = NextormDriverSupport.TestConnection(config);
        MessageBox.Show(
            this,
            succeeded
                ? IsServerSelected
                    ? "Connection succeeded."
                    : $"Connection succeeded: opened '{DatabaseFile}'."
                : $"Connection failed: {summary}. Check the connection settings, then try again.",
            "Nextorm connection",
            MessageBoxButtons.OK,
            succeeded ? MessageBoxIcon.Information : MessageBoxIcon.Error);
    }

    private void OnOk(object? sender, EventArgs e)
    {
        if (IsServerSelected)
        {
            if (string.IsNullOrWhiteSpace(ServerConnectionString))
            {
                MessageBox.Show(this, $"Enter a {SelectedDisplayName} connection string first.", "Nextorm connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }

            try
            {
                _ = Config;
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(
                    this,
                    $"Connection string is not valid: {NextormDriverSupport.FormatConfigurationError(ex)}",
                    "Nextorm connection",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
            }

            return;
        }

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
        if (IsServerSelected)
        {
            if (string.IsNullOrWhiteSpace(ServerConnectionString))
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
                _connectionStringTextBox.Text = ServerConnectionString;
            }

            return;
        }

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
