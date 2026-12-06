using DevTrackSystem.Application;
using DevTrackSystem.Domain;

namespace DevTrackSystem.Presentation;

internal sealed class TwoTextDialog : Form
{
    private readonly TextBox _first = new();
    private readonly TextBox _second = new();
    public string FirstValue => _first.Text;
    public string SecondValue => _second.Text;
    public TwoTextDialog(string title, string firstLabel, string secondLabel)
    {
        Text = title; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ClientSize = new Size(390, 230); BackColor = Color.White;
        Controls.Add(LoginForm.MakeLabel(firstLabel, 24, 20)); _first.SetBounds(24, 43, 340, 32); Controls.Add(_first);
        Controls.Add(LoginForm.MakeLabel(secondLabel, 24, 88)); _second.SetBounds(24, 111, 340, 32); Controls.Add(_second);
        var ok = LoginForm.MakeButton("Створити", 24, 166, 160, 36); ok.DialogResult = DialogResult.OK;
        var cancel = new Button { Text = "Скасувати", Location = new Point(200, 166), Size = new Size(164, 36), DialogResult = DialogResult.Cancel };
        Controls.AddRange([ok, cancel]); AcceptButton = ok; CancelButton = cancel;
    }
}

internal sealed class TimeDialog : Form
{
    private readonly NumericUpDown _hours = new() { DecimalPlaces = 1, Minimum = 0.1M, Maximum = 24, Increment = 0.5M, Value = 1.0M };
    private readonly TextBox _note = new() { Multiline = true };
    public double Hours => (double)_hours.Value;
    public string Note => _note.Text;
    public TimeDialog()
    {
        Text = "Облік часу"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; ClientSize = new Size(400, 240); BackColor = Color.White;
        Controls.Add(LoginForm.MakeLabel("ВИТРАЧЕНО (ГОДИНИ)", 24, 20)); _hours.SetBounds(24, 43, 342, 32); Controls.Add(_hours);
        Controls.Add(LoginForm.MakeLabel("КОМЕНТАР", 24, 84)); _note.SetBounds(24, 107, 342, 55); Controls.Add(_note);
        var ok = LoginForm.MakeButton("Записати", 24, 184, 160, 36); ok.DialogResult = DialogResult.OK; var cancel = new Button { Text = "Скасувати", Location = new Point(200, 184), Size = new Size(166, 36), DialogResult = DialogResult.Cancel };
        Controls.AddRange([ok, cancel]); AcceptButton = ok; CancelButton = cancel;
    }
}

internal sealed class WorkItemDialog : Form
{
    private readonly WorkItemService _service;
    private readonly AppUser _user;
    private readonly int _sprintId;
    private readonly int? _itemId;
    private readonly TextBox _title = new();
    private readonly ComboBox _type = EnumCombo<WorkItemType>();
    private readonly ComboBox _priority = EnumCombo<WorkPriority>();
    private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _estimate = new() { DecimalPlaces = 1, Minimum = 0, Maximum = 1000, Increment = 0.5M };
    private readonly RichTextBox _description = new() { DetectUrls = true, AcceptsTab = true };
    private readonly Label _attachments = new() { AutoSize = true, ForeColor = Color.FromArgb(75, 90, 112) };
    private WorkItem? _item;

    public WorkItemDialog(WorkItemService service, AppUser user, int sprintId, int? itemId)
    {
        _service = service; _user = user; _sprintId = sprintId; _itemId = itemId;
        Text = itemId.HasValue ? "Завдання" : "Нове завдання"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.Sizable; MinimumSize = new Size(760, 650); Size = new Size(820, 690); BackColor = Color.White;
        Build(); Shown += async (_, _) => await LoadItemAsync();
    }

    private void Build()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24), AutoScroll = true };
        panel.Controls.Add(LoginForm.MakeLabel("НАЗВА", 24, 16)); _title.SetBounds(24, 39, 720, 34); panel.Controls.Add(_title);
        panel.Controls.Add(LoginForm.MakeLabel("ТИП", 24, 84)); _type.SetBounds(24, 107, 220, 32); panel.Controls.Add(_type);
        panel.Controls.Add(LoginForm.MakeLabel("ПРІОРИТЕТ", 264, 84)); _priority.SetBounds(264, 107, 220, 32); panel.Controls.Add(_priority);
        panel.Controls.Add(LoginForm.MakeLabel("СТАТУС", 504, 84)); _status.SetBounds(504, 107, 240, 32); panel.Controls.Add(_status);
        panel.Controls.Add(LoginForm.MakeLabel("ОЦІНКА (ГОДИНИ)", 24, 153)); _estimate.SetBounds(24, 176, 220, 32); panel.Controls.Add(_estimate);
        panel.Controls.Add(LoginForm.MakeLabel("ОПИС / КРОКИ ВІДТВОРЕННЯ / ОЧІКУВАНИЙ РЕЗУЛЬТАТ", 24, 222)); _description.SetBounds(24, 246, 720, 270); _description.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; panel.Controls.Add(_description);
        var attach = LoginForm.MakeButton("Додати скриншот", 24, 532, 170, 34); attach.Click += async (_, _) => await AddImageAsync(); panel.Controls.Add(attach);
        _attachments.SetBounds(210, 541, 530, 24); panel.Controls.Add(_attachments);
        var save = LoginForm.MakeButton("Зберегти", 24, 580, 150, 36); save.Click += async (_, _) => await SaveAsync(); panel.Controls.Add(save);
        var cancel = new Button { Text = "Скасувати", Location = new Point(190, 580), Size = new Size(150, 36), DialogResult = DialogResult.Cancel }; panel.Controls.Add(cancel); Controls.Add(panel); CancelButton = cancel;
        _status.Items.Clear();
        var allowed = _user.Role switch { UserRole.Developer => new[] { WorkStatus.InProgress, WorkStatus.InTesting }, UserRole.QA => new[] { WorkStatus.Done }, _ => Enum.GetValues<WorkStatus>() };
        foreach (var status in allowed) _status.Items.Add(status);
        if (_user.Role != UserRole.ProjectManager) { _title.ReadOnly = true; _type.Enabled = false; _priority.Enabled = false; _estimate.Enabled = false; _description.ReadOnly = true; }
        if (_user.Role == UserRole.QA) { _title.ReadOnly = true; _type.Enabled = false; _priority.Enabled = false; _estimate.Enabled = false; _description.ReadOnly = true; }
    }

    private static ComboBox EnumCombo<T>() where T : struct, Enum => new() { DropDownStyle = ComboBoxStyle.DropDownList, DataSource = Enum.GetValues<T>() };

    private async Task LoadItemAsync()
    {
        if (_itemId is null) { _item = new WorkItem { SprintId = _sprintId, Status = WorkStatus.ToDo, Type = WorkItemType.Feature, Priority = WorkPriority.Low, DescriptionRtf = "" }; return; }
        _item = await _service.GetItemAsync(_itemId.Value);
        if (_item is null) { MessageBox.Show(this, "Завдання не знайдено."); DialogResult = DialogResult.Cancel; Close(); return; }
        _title.Text = _item.Title; _type.SelectedItem = _item.Type; _priority.SelectedItem = _item.Priority; _estimate.Value = (decimal)_item.EstimatedHours;
        _status.SelectedItem = _status.Items.Contains(_item.Status) ? _item.Status : _status.Items[0];
        try { _description.Rtf = _item.DescriptionRtf; } catch { _description.Text = _item.DescriptionRtf; }
        _attachments.Text = $"У БД збережено скриншотів: {_item.Attachments.Count}";
    }

    private async Task AddImageAsync()
    {
        if (_item is null) return;
        using var picker = new OpenFileDialog { Filter = "Зображення|*.png;*.jpg;*.jpeg;*.gif;*.bmp", Multiselect = false };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try { await _service.AddAttachmentAsync(_item, picker.FileName); _attachments.Text = $"У БД збережено скриншотів: {_item.Attachments.Count}"; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не вдалося додати файл"); }
    }

    private async Task SaveAsync()
    {
        if (_item is null) return;
        if (_item.Id == 0 && string.IsNullOrWhiteSpace(_title.Text)) { MessageBox.Show(this, "Вкажіть назву завдання."); return; }
        _item.Title = _itemId is null ? _title.Text.Trim() : _item.Title;
        if (_user.Role == UserRole.ProjectManager) { _item.Type = (WorkItemType)_type.SelectedItem!; _item.Priority = (WorkPriority)_priority.SelectedItem!; _item.EstimatedHours = (double)_estimate.Value; _item.DescriptionRtf = _description.Rtf ?? ""; }
        _item.Status = (WorkStatus)_status.SelectedItem!;
        try { await _service.SaveAsync(_item, _user); DialogResult = DialogResult.OK; Close(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Заборонений перехід", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
