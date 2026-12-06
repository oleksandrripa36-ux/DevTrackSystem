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
    private Button _save = null!;
    private Button _attach = null!;

    public WorkItemDialog(WorkItemService service, AppUser user, int sprintId, int? itemId)
    {
        _service = service; _user = user; _sprintId = sprintId; _itemId = itemId;
        Text = itemId.HasValue ? "Завдання" : "Нове завдання"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.Sizable; MinimumSize = new Size(760, 650); Size = new Size(820, 690); BackColor = Color.White;
        Build(); Shown += async (_, _) => await LoadItemAsync();
    }

    private void Build()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24), AutoScroll = true };
        Controls.Add(panel);
        panel.Controls.Add(LoginForm.MakeLabel("НАЗВА", 24, 16)); _title.SetBounds(24, 39, 720, 34); panel.Controls.Add(_title); _title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        panel.Controls.Add(LoginForm.MakeLabel("ТИП", 24, 84)); _type.SetBounds(24, 107, 220, 32); panel.Controls.Add(_type);
        panel.Controls.Add(LoginForm.MakeLabel("ПРІОРИТЕТ", 264, 84)); _priority.SetBounds(264, 107, 220, 32); panel.Controls.Add(_priority);
        panel.Controls.Add(LoginForm.MakeLabel("СТАТУС", 504, 84)); _status.SetBounds(504, 107, 240, 32); panel.Controls.Add(_status);
        panel.Controls.Add(LoginForm.MakeLabel("ОЦІНКА (ГОДИНИ)", 24, 153)); _estimate.SetBounds(24, 176, 220, 32); panel.Controls.Add(_estimate);
        panel.Controls.Add(LoginForm.MakeLabel("ОПИС / КРОКИ ВІДТВОРЕННЯ / ОЧІКУВАНИЙ РЕЗУЛЬТАТ", 24, 222)); _description.SetBounds(24, 246, 720, 270); panel.Controls.Add(_description); _description.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _attach = LoginForm.MakeButton("Додати скриншот", 24, 532, 170, 34);
        _attach.Enabled = false;
        _attach.Click += async (_, _) => await AddImageAsync();
        panel.Controls.Add(_attach);
        _attach.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _attachments.SetBounds(210, 541, 530, 24); panel.Controls.Add(_attachments); _attachments.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _save = LoginForm.MakeButton("Зберегти", 24, 580, 150, 36);
        _save.Enabled = false;
        _save.Click += async (_, _) => await SaveAsync();
        panel.Controls.Add(_save);
        _save.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        var cancel = new Button { Text = "Скасувати", Location = new Point(190, 580), Size = new Size(150, 36), DialogResult = DialogResult.Cancel }; panel.Controls.Add(cancel); cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; CancelButton = cancel;
        _status.DataSource = _user.Role switch
        {
            UserRole.Developer => new[] { WorkStatus.InProgress, WorkStatus.InTesting },
            UserRole.QA => new[] { WorkStatus.Done },
            _ => Enum.GetValues<WorkStatus>()
        };
        if (_user.Role != UserRole.ProjectManager)
        {
            _title.ReadOnly = true;
            _type.Enabled = false;
            _priority.Enabled = false;
            _estimate.Enabled = false;
            _description.ReadOnly = true;
        }
    }

    private static ComboBox EnumCombo<T>() where T : struct, Enum => new() { DropDownStyle = ComboBoxStyle.DropDownList, DataSource = Enum.GetValues<T>() };

    private async Task LoadItemAsync()
    {
        try
        {
            if (_itemId is not int id)
            {
                _type.SelectedItem = WorkItemType.Feature;
                _priority.SelectedItem = WorkPriority.Low;
                _status.SelectedItem = WorkStatus.ToDo;
                _attachments.Text = "Спочатку збережіть завдання, щоб додати скриншот.";
                _save.Enabled = true;
                return;
            }

            _item = await _service.GetItemAsync(id, _user.CompanyId)
                ?? throw new InvalidOperationException("Завдання не знайдено.");
            if (IsDisposed) return;

            _title.Text = _item.Title;
            _type.SelectedItem = _item.Type;
            _priority.SelectedItem = _item.Priority;
            _estimate.Value = Math.Clamp((decimal)_item.EstimatedHours, _estimate.Minimum, _estimate.Maximum);
            _status.SelectedItem = _status.Items.Contains(_item.Status) ? _item.Status : _status.Items[0];
            try
            {
                _description.Rtf = _item.DescriptionRtf;
            }
            catch (ArgumentException)
            {
                _description.Text = _item.DescriptionRtf;
            }
            ShowAttachmentCount(_item.Attachments.Count);
            _save.Enabled = true;
            _attach.Enabled = true;
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            MessageBox.Show(this, ex.Message, "Не вдалося відкрити завдання");
            DialogResult = DialogResult.Cancel;
        }
    }

    private void ShowAttachmentCount(int count) => _attachments.Text = $"У БД збережено скриншотів: {count}";

    private async Task AddImageAsync()
    {
        if (_itemId is not int id) return;
        using var picker = new OpenFileDialog { Filter = "Зображення|*.png;*.jpg;*.jpeg;*.gif;*.bmp", Multiselect = false };
        if (picker.ShowDialog(this) != DialogResult.OK) return;

        _attach.Enabled = false;
        try
        {
            var count = await _service.AddAttachmentAsync(id, _user, picker.FileName);
            if (!IsDisposed) ShowAttachmentCount(count);
        }
        catch (Exception ex)
        {
            if (!IsDisposed) MessageBox.Show(this, ex.Message, "Не вдалося додати файл");
        }
        finally
        {
            if (!IsDisposed) _attach.Enabled = true;
        }
    }

    private async Task SaveAsync()
    {
        if (_status.SelectedItem is not WorkStatus status ||
            _type.SelectedItem is not WorkItemType type ||
            _priority.SelectedItem is not WorkPriority priority)
        {
            MessageBox.Show(this, "Виберіть тип, пріоритет і статус.");
            return;
        }

        var edit = new WorkItemEdit(_itemId, _sprintId, _title.Text, type, priority, status,
            _description.Rtf ?? "", (double)_estimate.Value);
        _save.Enabled = false;
        try
        {
            await _service.SaveAsync(edit, _user);
            if (!IsDisposed) DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
                MessageBox.Show(this, ex.Message, "Не вдалося зберегти завдання", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed) _save.Enabled = true;
        }
    }
}
