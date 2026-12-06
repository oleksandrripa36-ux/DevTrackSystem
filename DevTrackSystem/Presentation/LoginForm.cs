using DevTrackSystem.Application;
using DevTrackSystem.Infrastructure;
using DevTrackSystem.Domain;

namespace DevTrackSystem.Presentation;

public sealed class LoginForm : Form
{
    private readonly string _databasePath;
    private readonly TextBox _login = new() { PlaceholderText = "Логін", Text = "pm" };
    private readonly TextBox _password = new() { PlaceholderText = "Пароль", Text = "devtrack123", UseSystemPasswordChar = true };
    private readonly Label _message = new() { ForeColor = Color.Firebrick, AutoSize = true };

    public LoginForm(string databasePath)
    {
        _databasePath = databasePath;
        Text = "DevTrack System — Вхід";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(440, 410);
        BackColor = Color.FromArgb(245, 247, 251);
        var header = new Panel { Dock = DockStyle.Top, Height = 130, BackColor = Color.FromArgb(28, 48, 82) };
        var title = new Label { Text = "DevTrack", Font = new Font("Segoe UI", 26, FontStyle.Bold), ForeColor = Color.White, Location = new Point(34, 23), AutoSize = true };
        var subtitle = new Label { Text = "КЕРУВАННЯ ПРОЄКТАМИ РОЗРОБКИ ПЗ", Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = Color.FromArgb(160, 190, 230), Location = new Point(39, 78), AutoSize = true };
        header.Controls.AddRange([title, subtitle]);
        Controls.Add(header);
        var loginLabel = MakeLabel("Логін", 36, 155);
        _login.SetBounds(36, 178, 368, 34);
        var passwordLabel = MakeLabel("Пароль", 36, 224);
        _password.SetBounds(36, 247, 368, 34);
        var button = MakeButton("Увійти", 36, 299, 368, 42);
        button.Click += async (_, _) => await SignInAsync();
        _message.SetBounds(36, 350, 368, 28);
        Controls.AddRange([loginLabel, _login, passwordLabel, _password, button, _message]);
        AcceptButton = button;
    }

    private async Task SignInAsync()
    {
        AppUser? user;
        await using (var db = new DevTrackDbContext(_databasePath))
            user = await new AuthService(db).LoginAsync(_login.Text.Trim(), _password.Text);

        if (user is null) { _message.Text = "Неправильний логін або пароль."; return; }
        Hide();
        using var form = new MainForm(_databasePath, user);
        form.ShowDialog(this);
        Close();
    }

    internal static Label MakeLabel(string text, int x, int y) => new() { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Color.FromArgb(68, 80, 101), Font = new Font("Segoe UI", 9, FontStyle.Bold) };
    internal static Button MakeButton(string text, int x, int y, int w, int h) => new() { Text = text, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(51, 104, 186), ForeColor = Color.White, Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand };
}
