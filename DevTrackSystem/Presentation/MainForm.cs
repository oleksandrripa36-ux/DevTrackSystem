using DevTrackSystem.Application;
using DevTrackSystem.Domain;

namespace DevTrackSystem.Presentation;

public sealed class MainForm : Form
{
    private readonly AppUser _user;
    private readonly WorkItemService _service;
    private readonly TimesheetService _timesheet;
    private bool _busy;
    private readonly ComboBox _projects = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _sprints = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly Label _summary = new() { AutoSize = true, ForeColor = Color.FromArgb(75, 90, 112) };

    public MainForm(string databasePath, AppUser user)
    {
        _user = user;
        _service = new WorkItemService(databasePath);
        _timesheet = new TimesheetService(databasePath);
        Text = "DevTrack System"; WindowState = FormWindowState.Maximized; MinimumSize = new Size(1060, 620); BackColor = Color.FromArgb(245, 247, 251);
        BuildLayout();
        Shown += async (_, _) => await RunAsync(LoadProjectsAsync);
    }

    private void BuildLayout()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Color.FromArgb(28, 48, 82) };
        top.Controls.Add(new Label { Text = "DevTrack", Font = new Font("Segoe UI", 19, FontStyle.Bold), ForeColor = Color.White, Location = new Point(24, 18), AutoSize = true });
        top.Controls.Add(new Label { Text = $"{_user.DisplayName}  •  {_user.Role switch { UserRole.ProjectManager => "Project Manager", UserRole.Developer => "Developer", _ => "QA" }}", Font = new Font("Segoe UI", 10), ForeColor = Color.FromArgb(215, 226, 242), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(Width - 300, 29) });
        Controls.Add(top);

        var filters = new Panel { Dock = DockStyle.Top, Height = 88, Padding = new Padding(24, 14, 24, 8), BackColor = Color.White };
        filters.Controls.Add(LoginForm.MakeLabel("ПРОЄКТ", 24, 8)); _projects.Location = new Point(24, 31); filters.Controls.Add(_projects);
        filters.Controls.Add(LoginForm.MakeLabel("СПРИНТ", 276, 8)); _sprints.Location = new Point(276, 31); filters.Controls.Add(_sprints);
        var newProject = LoginForm.MakeButton("+ Проєкт / спринт", 480, 29, 160, 35); newProject.Enabled = _user.Role == UserRole.ProjectManager; newProject.Click += async (_, _) => await RunAsync(CreateProjectAsync); filters.Controls.Add(newProject);
        var newTask = LoginForm.MakeButton("+ Завдання", 650, 29, 126, 35); newTask.Enabled = _user.Role == UserRole.ProjectManager; newTask.Click += async (_, _) => await RunAsync(CreateTaskAsync); filters.Controls.Add(newTask);
        var edit = LoginForm.MakeButton("Відкрити", 786, 29, 105, 35); edit.Click += async (_, _) => await RunAsync(EditSelectedAsync); filters.Controls.Add(edit);
        var log = LoginForm.MakeButton("Записати час", 901, 29, 130, 35); log.Click += async (_, _) => await RunAsync(LogTimeAsync); filters.Controls.Add(log);
        _projects.SelectionChangeCommitted += async (_, _) => await RunAsync(LoadSprintsAsync);
        _sprints.SelectionChangeCommitted += async (_, _) => await RunAsync(LoadItemsAsync);
        Controls.Add(filters);

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 20) };
        var headingRow = new Panel { Dock = DockStyle.Top, Height = 40 };
        var heading = new Label { Text = "Завдання спринту", Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(34, 48, 70), Dock = DockStyle.Fill };
        headingRow.Controls.Add(heading);
        if (_user.Role == UserRole.ProjectManager)
        {
            var export = LoginForm.MakeButton("Експорт XLSX", 0, 0, 150, 36);
            export.Dock = DockStyle.Right;
            export.Click += async (_, _) => await RunAsync(ExportTimesheetAsync);
            headingRow.Controls.Add(export);
            export.BringToFront();
        }
        _summary.Dock = DockStyle.Top; _summary.Height = 30;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", DataPropertyName = "Id", FillWeight = 35 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Назва", DataPropertyName = "Title", FillWeight = 190 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Тип", DataPropertyName = "TypeLabel", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Пріоритет", DataPropertyName = "PriorityLabel", FillWeight = 70 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Статус", DataPropertyName = "StatusLabel", FillWeight = 85 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Оцінка", DataPropertyName = "EstimatedLabel", FillWeight = 55 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Витрачено", DataPropertyName = "LoggedLabel", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Виконавець", DataPropertyName = "AssigneeLabel", FillWeight = 100 });
        _grid.CellDoubleClick += async (_, _) => await RunAsync(EditSelectedAsync);
        content.Controls.Add(_grid); content.Controls.Add(_summary); content.Controls.Add(headingRow);
        Controls.Add(content);
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        _projects.Enabled = _sprints.Enabled = false;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            if (!IsDisposed) MessageBox.Show(this, ex.Message, "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed) _projects.Enabled = _sprints.Enabled = true;
            _busy = false;
        }
    }

    private async Task LoadProjectsAsync()
    {
        _projects.DisplayMember = nameof(Project.Name);
        _projects.ValueMember = nameof(Project.Id);
        _projects.DataSource = await _service.GetProjectsAsync(_user.CompanyId);
        await LoadSprintsAsync();
    }

    private async Task LoadSprintsAsync()
    {
        _sprints.DisplayMember = nameof(Sprint.Name);
        _sprints.ValueMember = nameof(Sprint.Id);
        _sprints.DataSource = _projects.SelectedItem is Project project
            ? await _service.GetSprintsAsync(project.Id, _user.CompanyId)
            : null;
        await LoadItemsAsync();
    }

    private async Task LoadItemsAsync()
    {
        if (_sprints.SelectedItem is not Sprint sprint)
        {
            _grid.DataSource = null;
            _summary.Text = _projects.Items.Count == 0 ? "Проєктів поки немає." : "Оберіть спринт.";
            return;
        }

        var items = await _service.GetItemsAsync(sprint.Id, _user.CompanyId);
        _grid.DataSource = items.Select(item => new WorkItemRow(item)).ToList();
        _summary.Text = $"{items.Count} завдань   •   Завершено: {items.Count(x => x.Status == WorkStatus.Done)}   •   Оцінка: {items.Sum(x => x.EstimatedHours):0.#} год   •   Витрачено: {items.Sum(x => x.LoggedHours):0.#} год";
    }

    private async Task CreateProjectAsync()
    {
        using var dialog = new TwoTextDialog("Новий проєкт", "Назва проєкту", "Перший спринт");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await _service.CreateProjectAndSprintAsync(_user, dialog.FirstValue, dialog.SecondValue);
        await LoadProjectsAsync();
    }

    private async Task CreateTaskAsync()
    {
        if (_sprints.SelectedItem is not Sprint sprint) { MessageBox.Show(this, "Оберіть спринт."); return; }
        using var dialog = new WorkItemDialog(_service, _user, sprint.Id, null);
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadItemsAsync();
    }

    private async Task EditSelectedAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not WorkItemRow row) return;
        using var dialog = new WorkItemDialog(_service, _user, row.Item.SprintId, row.Item.Id);
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadItemsAsync();
    }

    private async Task LogTimeAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not WorkItemRow row) { MessageBox.Show(this, "Оберіть завдання."); return; }
        using var dialog = new TimeDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await _service.LogTimeAsync(row.Item.Id, _user, dialog.Hours, dialog.Note);
        await LoadItemsAsync();
    }

    private async Task ExportTimesheetAsync()
    {
        if (_sprints.SelectedItem is not Sprint sprint)
        {
            MessageBox.Show(this, "Оберіть спринт для звіту.");
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "Книга Excel (*.xlsx)|*.xlsx",
            DefaultExt = "xlsx",
            AddExtension = true,
            FileName = $"Timesheet-Sprint-{sprint.Id}.xlsx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var workbook = await _timesheet.ExportAsync(sprint.Id, _user);
        var directory = Path.GetDirectoryName(dialog.FileName)!;
        var temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, workbook);
            File.Move(temporary, dialog.FileName, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        MessageBox.Show(this, "Звіт XLSX збережено.", "DevTrack");
    }

    private sealed class WorkItemRow(WorkItem item)
    {
        public WorkItem Item { get; } = item;
        public int Id => Item.Id;
        public string Title => Item.Title;
        public string TypeLabel => Item.Type == WorkItemType.Bug ? "Баг" : "Фіча";
        public string PriorityLabel => Item.Priority switch { WorkPriority.Blocker => "Blocker", WorkPriority.High => "High", _ => "Low" };
        public string StatusLabel => Item.Status switch { WorkStatus.InProgress => "In Progress", WorkStatus.InTesting => "In Testing", WorkStatus.Done => "Done", _ => "To Do" };
        public string EstimatedLabel => $"{Item.EstimatedHours:0.#} год";
        public string LoggedLabel => $"{Item.LoggedHours:0.#} год";
        public string AssigneeLabel => Item.Assignee?.DisplayName ?? "—";
    }
}
