using ClosedXML.Excel;
using DevTrackSystem.Application;
using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var folder = Path.Combine(Path.GetTempPath(), $"devtrack-check-{Guid.NewGuid():N}");
Directory.CreateDirectory(folder);
var path = Path.Combine(folder, "test.db");
var work = new WorkItemService(path);
var reports = new TimesheetService(path);
try
{
    AppUser manager, developer, qa;
    await using (var db = new DevTrackDbContext(path))
    {
        await DatabaseInitializer.InitializeAsync(db);
        await DatabaseInitializer.InitializeAsync(db);
        Check(await db.Companies.CountAsync() == 1 && await db.Users.CountAsync() == 3,
            "T01", "Повторна ініціалізація не створює дублікатів.");
        var auth = new AuthService(db);
        Check(await auth.LoginAsync("pm", "incorrect") is null &&
              await auth.LoginAsync("missing", "devtrack123") is null,
            "T02", "Помилкові облікові дані відхилено.");
        manager = (await auth.LoginAsync("pm", "devtrack123"))!;
        developer = (await auth.LoginAsync("dev", "devtrack123"))!;
        qa = (await auth.LoginAsync("qa", "devtrack123"))!;
        Check(manager?.Role == UserRole.ProjectManager && developer?.Role == UserRole.Developer && qa?.Role == UserRole.QA,
            "T03", "Облікові записи повернули три очікувані ролі.");
    }

    var company = manager!.CompanyId;
    var demoProject = (await work.GetProjectsAsync(company)).Single();
    var demo = (await work.GetSprintsAsync(demoProject.Id, company)).Single();
    var initial = await work.GetItemsAsync(demo.Id, company);
    var bug = initial.Single(item => item.Type == WorkItemType.Bug);
    Check(initial.Count == 2 && initial.Sum(item => item.EstimatedHours) == 11 &&
          initial.Sum(item => item.LoggedHours) == 0, "T04", "Два завдання, оцінка 11 год, факт 0 год.");

    await work.CreateProjectAndSprintAsync(manager, " Перевірка ", " Спринт перевірки ");
    var project = (await work.GetProjectsAsync(company)).Single(item => item.Name == "Перевірка");
    var sprint = (await work.GetSprintsAsync(project.Id, company)).Single();
    Check(sprint.Name == "Спринт перевірки" && (sprint.EndDate - sprint.StartDate).TotalDays == 14,
        "T05", "Збережено проєкт та перший спринт на 14 днів.");

    const string rtf = @"{\rtf1\ansi \b Steps\b0\par Expected output}";
    var newTask = new WorkItemEdit(null, sprint.Id, "Сценарій RTF", WorkItemType.Bug,
        WorkPriority.High, WorkStatus.ToDo, rtf, 2.5);
    var newId = await work.SaveAsync(newTask, manager);
    Check(newId > 0 && (await work.GetItemAsync(newId, company))?.Status == WorkStatus.ToDo,
        "T06", "Менеджер створив завдання зі статусом To Do.");
    await Reject<InvalidOperationException>(() => work.SaveAsync(newTask, developer!));
    Check((await work.GetItemsAsync(sprint.Id, company)).Count == 1,
        "T07", "Створення завдання розробником відхилено.");

    var edit = new WorkItemEdit(bug.Id, demo.Id, bug.Title, bug.Type, bug.Priority,
        bug.Status, bug.DescriptionRtf, bug.EstimatedHours);
    await Reject<InvalidOperationException>(() => work.SaveAsync(edit with { Status = WorkStatus.Done }, qa!));
    Check((await work.GetItemAsync(bug.Id, company))?.Status == WorkStatus.ToDo,
        "T08", "QA не може завершити завдання з To Do.");
    await work.LogTimeAsync(bug.Id, developer!, 1.5, " Виправлення ");
    await Reject<ArgumentOutOfRangeException>(() => work.LogTimeAsync(bug.Id, developer!, 0, ""));
    await Reject<ArgumentOutOfRangeException>(() => work.LogTimeAsync(bug.Id, developer!, 24.1, ""));
    await Reject<ArgumentOutOfRangeException>(() => work.LogTimeAsync(bug.Id, developer!, double.NaN, ""));
    Check((await work.GetItemsAsync(demo.Id, company)).Single(item => item.Id == bug.Id).LoggedHours == 1.5,
        "T09", "Запис 1,5 год збережено. 0, 24,1 і NaN відхилено.");

    await Reject<InvalidOperationException>(() => work.SaveAsync(edit with { Status = WorkStatus.Done }, developer!));
    await work.SaveAsync(edit with { Status = WorkStatus.InProgress }, developer!);
    await work.SaveAsync(edit with { Status = WorkStatus.InTesting }, developer!);
    var inTesting = (await work.GetItemAsync(bug.Id, company))!;
    Check(inTesting.Status == WorkStatus.InTesting && inTesting.AssigneeId == developer!.Id,
        "T10", "Done для розробника відхилено. In Testing збережено.");
    await using (var readback = new DevTrackDbContext(path))
        Check(await readback.WorkItems.AnyAsync(item => item.Id == bug.Id && item.Status == WorkStatus.InTesting),
            "T11", "Новий контекст читає In Testing із SQLite.");

    var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a77sAAAAASUVORK5CYII=");
    var attachment = Path.Combine(folder, "check.png");
    await File.WriteAllBytesAsync(attachment, png);
    var count = await work.AddAttachmentAsync(newId, manager, attachment);
    var withImage = (await work.GetItemAsync(newId, company))!;
    var savedImage = withImage.Attachments.Single();
    Check(count == 1 && savedImage.Data.SequenceEqual(png) && savedImage.ContentType == "image/png" &&
        withImage.DescriptionRtf == rtf, "T12", "RTF і байти вкладення збігаються після читання.");

    await work.LogTimeAsync(bug.Id, qa!, 0.5, "Перевірка");
    await work.SaveAsync(edit with { Status = WorkStatus.Done }, qa!);
    var rows = await work.GetItemsAsync(demo.Id, company);
    var completed = rows.Single(item => item.Id == bug.Id);
    Check(completed.Status == WorkStatus.Done, "T13", "QA завершив завдання з In Testing.");
    Check(completed.LoggedHours == 2 && completed.EstimatedHours == 3 && rows.Sum(item => item.EstimatedHours) == 11
        && rows.Sum(item => item.LoggedHours) == 2, "T14", "Баг: план 3 год, факт 2 год. Спринт: план 11, факт 2.");

    await Reject<InvalidOperationException>(() => work.SaveAsync(newTask with { Id = newId, Status = WorkStatus.Done }, qa!));
    await work.CreateProjectAndSprintAsync(manager, "Після відхилення", "Новий спринт");
    await work.LogTimeAsync(newId, manager, 1, "Наступна операція");
    Check((await work.GetItemAsync(newId, company))?.Status == WorkStatus.ToDo,
        "T15", "Після нового проєкту та запису часу відхилений Done не потрапив до SQLite.");

    var bytes = await reports.ExportAsync(demo.Id, manager);
    using (var book = new XLWorkbook(new MemoryStream(bytes)))
    {
        var tasks = book.Worksheet("Завдання");
        var team = book.Worksheet("Команда");
        var logs = book.Worksheet("Записи часу");
        Check(book.Worksheets.Count == 3 && tasks.Cell("E7").GetDouble() == 11 &&
              tasks.Cell("F7").GetDouble() == 2 && tasks.Cell("G7").GetDouble() == -9 &&
              team.Cell("C7").GetValue<int>() == 2 && team.Cell("D7").GetDouble() == 2 &&
              logs.Cell("E5").GetDouble() == 1.5 && logs.Cell("E6").GetDouble() == 0.5 &&
              !tasks.Cell("B5").HasFormula && logs.Cell("A5").DataType == XLDataType.DateTime,
            "T16", "XLSX відкрито, звірено дані трьох аркушів, підсумки й типи клітинок.");
    }
    if (args.Length == 2 && args[0] == "--xlsx")
        await File.WriteAllBytesAsync(args[1], bytes);

    var emptyProject = (await work.GetProjectsAsync(company)).Single(item => item.Name == "Після відхилення");
    var emptySprint = (await work.GetSprintsAsync(emptyProject.Id, company)).Single();
    var empty = await reports.ExportAsync(emptySprint.Id, manager);
    using (var book = new XLWorkbook(new MemoryStream(empty)))
        Check(book.Worksheet("Завдання").Cell("E5").GetDouble() == 0 &&
              book.Worksheet("Команда").Cell("D5").GetDouble() == 0 &&
              book.Worksheet("Записи часу").LastRowUsed()!.RowNumber() == 4,
            "T17", "Порожній спринт дає коректний XLSX із нульовими підсумками.");

    await Reject<InvalidOperationException>(() => reports.ExportAsync(demo.Id, qa!));
    var foreign = new AppUser { CompanyId = -1, Id = manager.Id, Role = UserRole.ProjectManager };
    await Reject<InvalidOperationException>(() => reports.ExportAsync(demo.Id, foreign));
    await Reject<InvalidOperationException>(() => work.SaveAsync(edit, foreign));
    Check(await work.GetItemAsync(bug.Id, foreign.CompanyId) is null, "T18",
        "QA й інша компанія не експортують звіт. Чуже завдання недоступне.");

    await using var first = new DevTrackDbContext(path);
    await using var second = new DevTrackDbContext(path);
    var firstCopy = await first.WorkItems.FindAsync(newId) ?? throw new Exception("Немає тестового завдання.");
    var secondCopy = await second.WorkItems.FindAsync(newId) ?? throw new Exception("Немає тестового завдання.");
    firstCopy.Status = WorkStatus.InProgress;
    await first.SaveChangesAsync();
    secondCopy.Status = WorkStatus.InTesting;
    await Reject<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    Check((await work.GetItemAsync(newId, company))?.Status == WorkStatus.InProgress,
        "T19", "Застарілий запис статусу відхилено, успішна зміна збережена.");
}
finally
{
    SqliteConnection.ClearAllPools();
    Directory.Delete(folder, recursive: true);
}

static void Check(bool condition, string id, string description)
{
    if (!condition)
        throw new InvalidOperationException($"{id} | {description}");
    Console.WriteLine($"{id} | {description}");
}

static async Task Reject<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Очікувалася помилка {typeof(T).Name}.");
}
