using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using ClosedXML.Excel;
using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using DevTrackSystem.Presentation;

internal static partial class Program
{
    private const string ProjectName = "A DevTrack — перевірка";
    private const string SprintName = "Спринт перевірки";
    private const string MainBug = "Баг: експорт обліку часу";
    private const string RejectedBug = "Баг: перевірка відхилення";
    private static readonly string Output = Path.GetFullPath("evidence");
    private static readonly List<string> Completed = [];
    private static string checkpoint = "initializing";

    [STAThread]
    private static int Main()
    {
        Directory.CreateDirectory(Output);
        ApplicationConfiguration.Initialize();
        using var context = new ApplicationContext();
        using var watchdog = new System.Threading.Timer(_ =>
        {
            File.WriteAllText(Path.Combine(Output, "error.txt"), "Timeout at " + checkpoint);
            Environment.Exit(1);
        }, null, TimeSpan.FromSeconds(85), Timeout.InfiniteTimeSpan);
        var testPath = Path.Combine(Path.GetTempPath(), "DevTrackUi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testPath);
        using (var db = new DevTrackDbContext(Path.Combine(testPath, "test.db")))
            DatabaseInitializer.InitializeAsync(db).GetAwaiter().GetResult();

        using var timer = new System.Windows.Forms.Timer { Interval = 10 };
        var exitCode = 0;
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            try
            {
                await VerifyAsync(Path.Combine(testPath, "test.db"));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                File.WriteAllText(Path.Combine(Output, "error.txt"), ex.ToString());
                exitCode = 1;
            }
            finally
            {
                File.WriteAllText(Path.Combine(Output, "results.json"), JsonSerializer.Serialize(Completed));
                Environment.Exit(exitCode);
            }
        };
        timer.Start();
        Application.Run(context);
        return exitCode;
    }

    private static async Task VerifyAsync(string database)
    {
        var pm = await Login(database, "pm", "01-Login");
        Assert(Controls<Label>(pm).Any(label => label.Text.Contains("Project Manager")), "U01 manager role");
        var grid = Controls<DataGridView>(pm).Single();
        Assert(grid.Visible && grid.Parent!.Top > Controls<ComboBox>(pm).First().Parent!.Bottom - 1, "main grid lies below the filter panel");
        await Capture(pm, "02-Main");
        Pass("U01");

        Click(pm, "+ Проєкт / спринт");
        var project = await Window("Новий проєкт");
        var fields = Controls<TextBox>(project).OrderBy(c => c.Top).ToArray();
        fields[0].Text = ProjectName;
        fields[1].Text = SprintName;
        await Capture(project, "03-Project");
        Click(project, "Створити");
        await WaitFor(() => !project.Visible && Controls<ComboBox>(pm).Any(c => c.Text == SprintName), "new sprint");
        await CreateBug(pm, MainBug, 3, "04-New-bug");
        await CreateBug(pm, RejectedBug, 1);
        Assert(Status(pm, MainBug) == "To Do", "U02 new bug status");
        await Capture(pm, "05-Bugs");
        Pass("U02");

        SelectRow(pm, MainBug);
        Click(pm, "Відкрити");
        var card = await Window("Завдання");
        await WaitFor(() => Button(card, "Додати скриншот").Enabled, "attachment button");
        Click(card, "Додати скриншот");
        await FileDialog(Path.Combine(Output, "01-Login.png"), "open");
        await WaitFor(() => Controls<Label>(card).Any(c => c.Text == "У БД збережено скриншотів: 1"), "saved attachment");
        Assert(Controls<RichTextBox>(card).Single().Bottom < Button(card, "Додати скриншот").Top, "card description lies above the attachment action");
        Assert(Button(card, "Зберегти").Bottom < Button(card, "Зберегти").Parent!.ClientSize.Height, "card save action fits in its viewport");
        await Capture(card, "06-Attachment");
        Pass("U05");
        Click(card, "Скасувати");
        await WaitFor(() => !card.Visible && FiltersReady(pm), "close card");
        await Close(pm);

        var dev = await Login(database, "dev");
        await ChangeStatus(dev, MainBug, WorkStatus.InProgress);
        await LogTime(dev, MainBug, 1.5m, "Реалізація", "07-Time");
        await ChangeStatus(dev, MainBug, WorkStatus.InTesting);
        await Capture(dev, "08-In-testing");
        await Close(dev);

        var qa = await Login(database, "qa");
        await LogTime(qa, MainBug, 0.5m, "Тестування");
        await ChangeStatus(qa, MainBug, WorkStatus.Done);
        Assert(Row(qa, MainBug).Cells[6].Value?.ToString() == "2 год", "U04 total of two hours");
        await Capture(qa, "09-Done-and-time");
        Pass("U03");
        Pass("U04");

        SelectRow(qa, RejectedBug);
        Click(qa, "Відкрити");
        var rejected = await Window("Завдання");
        await WaitFor(() => Button(rejected, "Зберегти").Enabled, "ready to attempt invalid status");
        Click(rejected, "Зберегти");
        var warning = await NativeWindow("Не вдалося зберегти завдання");
        await CaptureNative(warning, "10-Rejected");
        SendKeys.Send("{ENTER}");
        await WaitFor(() => Button(rejected, "Зберегти").Enabled, "rejected status warning dismissed");
        Click(rejected, "Скасувати");
        await WaitFor(() => !rejected.Visible && FiltersReady(qa), "close rejected card");
        await LogTime(qa, RejectedBug, 0.5m, "Перевірка після відмови");
        Assert(Status(qa, RejectedBug) == "To Do", "U07 rejected status remained To Do");
        await Capture(qa, "11-Rejected-status");
        Pass("U07");
        await Close(qa);

        pm = await Login(database, "pm");
        Assert(Status(pm, RejectedBug) == "To Do", "U07 persisted status after reopening");
        Click(pm, "Експорт XLSX");
        var workbookPath = Path.Combine(Output, "Timesheet-ui.xlsx");
        await FileDialog(workbookPath, "save", "12-Save-XLSX");
        var success = await NativeWindow("DevTrack");
        await CaptureNative(success, "13-Export-succeeded");
        SendKeys.Send("{ENTER}");
        await WaitFor(() => File.Exists(workbookPath) && FiltersReady(pm), "saved workbook");
        using (var workbook = new XLWorkbook(workbookPath))
        {
            var names = workbook.Worksheets.Select(sheet => sheet.Name);
            Assert(names.SequenceEqual(["Завдання", "Команда", "Записи часу"]), "U06 workbook sheets");
            var entries = workbook.Worksheet("Записи часу").RowsUsed().Where(row => row.RowNumber() >= 5).ToList();
            Assert(entries.Count == 3, "U06 three time entries");
            Assert(entries.Sum(row => row.Cell(5).GetDouble()) == 2.5, "U06 sprint time total");
            Assert(workbook.Worksheet("Завдання").CellsUsed().Any(c => c.GetString() == MainBug), "U06 expected work item");
        }
        Pass("U06");
        await Close(pm);
    }

    private static async Task<Form> Login(string database, string role, string? picture = null)
    {
        var login = new LoginForm(database);
        login.Show();
        Controls<TextBox>(login).Single(box => box.PlaceholderText == "Логін").Text = role;
        if (picture is not null) await Capture(login, picture);
        Click(login, "Увійти");
        var main = await Window("DevTrack System");
        await WaitFor(() => FiltersReady(main) && Controls<Label>(main).Any(c => c.Text.Contains("завдань")), "loaded main form");
        return main;
    }

    private static async Task CreateBug(Form main, string title, decimal estimate, string? picture = null)
    {
        Click(main, "+ Завдання");
        var dialog = await Window("Нове завдання");
        await WaitFor(() => Button(dialog, "Зберегти").Enabled, "new bug form");
        Controls<TextBox>(dialog).Single(c => c.Parent is Panel && c.Top == 39).Text = title;
        Controls<ComboBox>(dialog).Single(c => c.Items.Contains(WorkItemType.Bug)).SelectedItem = WorkItemType.Bug;
        Controls<NumericUpDown>(dialog).Single().Value = estimate;
        Controls<RichTextBox>(dialog).Single().Text = "Кроки: відкрити спринт і сформувати звіт.\nОчікуваний результат: книга XLSX містить записи часу.";
        if (picture is not null) await Capture(dialog, picture);
        Click(dialog, "Зберегти");
        await WaitFor(() => !dialog.Visible && FiltersReady(main) && Rows(main).Any(row => Equals(row.Cells[1].Value, title)), "new bug persisted");
    }

    private static async Task ChangeStatus(Form main, string title, WorkStatus status)
    {
        SelectRow(main, title);
        Click(main, "Відкрити");
        var dialog = await Window("Завдання");
        await WaitFor(() => Button(dialog, "Зберегти").Enabled, "status form");
        Controls<ComboBox>(dialog).Single(c => c.Items.Contains(status)).SelectedItem = status;
        Click(dialog, "Зберегти");
        await WaitFor(() => !dialog.Visible && FiltersReady(main), "status saved");
        var label = status switch { WorkStatus.InProgress => "In Progress", WorkStatus.InTesting => "In Testing", _ => "Done" };
        Assert(Status(main, title) == label, "status " + label);
    }

    private static async Task LogTime(Form main, string title, decimal hours, string note, string? picture = null)
    {
        SelectRow(main, title);
        Click(main, "Записати час");
        var dialog = await Window("Облік часу");
        Controls<NumericUpDown>(dialog).Single().Value = hours;
        Controls<TextBox>(dialog).Single(c => c.Multiline).Text = note;
        if (picture is not null) await Capture(dialog, picture);
        Click(dialog, "Записати");
        await WaitFor(() => !dialog.Visible && FiltersReady(main), "time entry saved");
    }

    private static async Task FileDialog(string path, string description, string? picture = null)
    {
        var dialog = await NativeWindow(null);
        if (picture is not null) await CaptureNative(dialog, picture);
        Assert(dialog == GetForegroundWindow(), description + " file dialog focus");
        checkpoint = description + " file dialog input";
        SendKeys.Send("%n");
        await Task.Delay(200);
        SendKeys.Send("^a");
        SendKeys.Send(path);
        await Task.Delay(200);
        SendKeys.Send("{ENTER}");
        await WaitFor(() => !IsWindowVisible(dialog), description + " file dialog closed");
    }

    private static async Task Capture(Form form, string name)
    {
        form.Activate();
        form.Refresh();
        await CaptureNative(form.Handle, name);
    }

    private static async Task CaptureNative(nint handle, string name)
    {
        await Task.Delay(300);
        Assert(GetWindowRect(handle, out var rect), "capture WindowRect " + name);
        var bounds = Rectangle.Intersect(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), SystemInformation.VirtualScreen);
        Assert(bounds.Width > 40 && bounds.Height > 40, "capture screen bounds " + name);
        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        Assert(bitmap.GetPixel(bounds.Width / 2, bounds.Height / 2).A == 255, "opaque capture " + name);
        bitmap.Save(Path.Combine(Output, name + ".png"), ImageFormat.Png);
        Console.WriteLine("Saved screenshot: " + name);
    }

    private static async Task<nint> NativeWindow(string? title)
    {
        nint found = 0;
        await WaitFor(() =>
        {
            var window = GetForegroundWindow();
            GetWindowThreadProcessId(window, out var pid);
            var className = new System.Text.StringBuilder(128);
            GetClassName(window, className, className.Capacity);
            var text = new System.Text.StringBuilder(256);
            GetWindowText(window, text, text.Capacity);
            if (pid != Environment.ProcessId || className.ToString() != "#32770" || (title is not null && text.ToString() != title))
                return false;
            found = window;
            return true;
        }, title ?? "common file dialog");
        return found;
    }

    private static async Task<Form> Window(string title)
    {
        Form? result = null;
        await WaitFor(() => (result = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Visible && f.Text == title)) is not null, title);
        return result!;
    }

    private static async Task Close(Form form)
    {
        form.BeginInvoke(form.Close);
        await WaitFor(() => !form.Visible, "close main window");
    }

    private static async Task WaitFor(Func<bool> condition, string description)
    {
        checkpoint = description;
        Console.WriteLine("Waiting for " + description);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(15))
                throw new TimeoutException("Timed out: " + description);
            await Task.Delay(75);
        }
    }

    private static IEnumerable<T> Controls<T>(Control root) where T : Control
        => root.Controls.Cast<Control>().SelectMany(control => (control is T typed ? new[] { typed } : []).Concat(Controls<T>(control)));
    private static Button Button(Form form, string text) => Controls<Button>(form).Single(b => b.Text == text);
    private static void Click(Form form, string text)
    {
        var button = Button(form, text);
        Assert(button.Enabled, "enabled button: " + text);
        button.BeginInvoke(button.PerformClick);
    }
    private static bool FiltersReady(Form form) => Controls<ComboBox>(form).All(c => c.Enabled);
    private static IEnumerable<DataGridViewRow> Rows(Form form) => Controls<DataGridView>(form).Single().Rows.Cast<DataGridViewRow>();
    private static DataGridViewRow Row(Form form, string title) => Rows(form).Single(row => Equals(row.Cells[1].Value, title));
    private static string? Status(Form form, string title) => Row(form, title).Cells[4].Value?.ToString();
    private static void SelectRow(Form form, string title) => Controls<DataGridView>(form).Single().CurrentCell = Row(form, title).Cells[1];
    private static void Assert(bool value, string description) { if (!value) throw new InvalidOperationException(description); }
    private static void Pass(string test)
    {
        Completed.Add(test);
        File.WriteAllText(Path.Combine(Output, "results.json"), JsonSerializer.Serialize(Completed));
        Console.WriteLine("Passed " + test);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, System.Text.StringBuilder name, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, System.Text.StringBuilder text, int length);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out RECT rect);
}
