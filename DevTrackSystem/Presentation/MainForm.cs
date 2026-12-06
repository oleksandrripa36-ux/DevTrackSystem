using DevTrackSystem.Application;
using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;

namespace DevTrackSystem.Presentation;

public sealed class MainForm : Form
{
    private readonly DevTrackDbContext _db;
    private readonly AppUser _user;
    private readonly WorkItemService _service;
    private readonly ComboBox _projects = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _sprints = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly Label _summary = new() { AutoSize = true, ForeColor = Color.FromArgb(75, 90, 112) };

    public MainForm(DevTrackDbContext db, AppUser user)
    {
        _db = db; _user = user; _service = new WorkItemService(db);
        Text = "DevTrack System"; WindowState = FormWindowState.Maximized; MinimumSize = new Size(950, 620); BackColor = Color.FromArgb(245, 247, 251);
        BuildLayout();
        Shown += async (_, _) => await LoadProjectsAsync();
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
        var newProject = LoginForm.MakeButton("+ Проєкт / спринт", 480, 29, 160, 35); newProject.Enabled = _user.Role == UserRole.ProjectManager; newProject.Click += async (_, _) => await CreateProjectAsync(); filters.Controls.Add(newProject);
        var newTask = LoginForm.MakeButton("+ Завдання", 650, 29, 126, 35); newTask.Enabled = _user.Role == UserRole.ProjectManager; newTask.Click += async (_, _) => await CreateTaskAsync(); filters.Controls.Add(newTask);
        var edit = LoginForm.MakeButton("Відкрити", 786, 29, 105, 35); edit.Click += async (_, _) => await EditSelectedAsync(); filters.Controls.Add(edit);
        var log = LoginForm.MakeButton("Записати час", 901, 29, 130, 35); log.Click += async (_, _) => await LogTimeAsync(); filters.Controls.Add(log);
        _projects.SelectedIndexChanged += async (_, _) => await LoadSprintsAsync();
        _sprints.SelectedIndexChanged += async (_, _) => await LoadItemsAsync();
        Controls.Add(filters);

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 20) };
        var heading = new Label { Text = "Завдання спринту", Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(34, 48, 70), Dock = DockStyle.Top, Height = 38 };
        _summary.Dock = DockStyle.Top; _summary.Height = 30;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", DataPropertyName = "Id", FillWeight = 35 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Назва", DataPropertyName = "Title", FillWeight = 190 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Тип", DataPropertyName = "TypeLabel", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Пріоритет", DataPropertyName = "PriorityLabel", FillWeight = 70 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Статус", DataPropertyName = "StatusLabel", FillWeight = 85 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Оцінка", DataPropertyName = "EstimatedLabel", FillWeight = 55 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Витрачено", DataPropertyName = "LoggedLabel", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Виконавець", DataPropertyName = "AssigneeLabel", FillWeight = 100 });
        _grid.CellDoubleClick += async (_, _) => await EditSelectedAsync();
        content.Controls.Add(_grid); content.Controls.Add(_summary); content.Controls.Add(heading);
        Controls.Add(content);
    }

    private async Task LoadProjectsAsync()
    {
        _projects.DataSource = await _service.GetProjectsAsync(_user.CompanyId); _projects.DisplayMember = "Name"; _projects.ValueMember = "Id";
        if (_projects.Items.Count == 0) _summary.Text = "Проєктів поки немає. Менеджер може створити перший проєкт.";
    }

    private async Task LoadSprintsAsync()
    {
        if (_projects.SelectedItem is not Project project) return;
        _sprints.DataSource = await _service.GetSprintsAsync(project.Id); _sprints.DisplayMember = "Name"; _sprints.ValueMember = "Id";
    }

    private async Task LoadItemsAsync()
    {
        if (_sprints.SelectedItem is not Sprint sprint) return;
        var items = await _service.GetItemsAsync(sprint.Id);
        var rows = items.Select(x => new WorkItemRow(x)).ToList();
        _grid.DataSource = rows;
        _summary.Text = $"{items.Count} завдань   •   Завершено: {items.Count(x => x.Status == WorkStatus.Done)}   •   Оцінка: {items.Sum(x => x.EstimatedHours):0.#} год   •   Витрачено: {items.Sum(x => x.LoggedHours):0.#} год";
    }

    private async Task CreateProjectAsync()
    {
        using var dialog = new TwoTextDialog("Новий проєкт", "Назва проєкту", "Перший спринт");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await _service.CreateProjectAndSprintAsync(_user.CompanyId, dialog.FirstValue, dialog.SecondValue);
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
        try { await _service.LogTimeAsync(row.Item.Id, _user, dialog.Hours, dialog.Note); await LoadItemsAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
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
