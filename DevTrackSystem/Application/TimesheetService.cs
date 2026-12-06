using ClosedXML.Excel;
using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Application;

public sealed class TimesheetService(string databasePath)
{
    public async Task<byte[]> ExportAsync(int sprintId, AppUser actor)
    {
        if (actor.Role != UserRole.ProjectManager)
            throw new InvalidOperationException("Експорт звіту доступний менеджеру проєкту.");

        await using var db = new DevTrackDbContext(databasePath);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var sprint = await db.Sprints.AsNoTracking().Include(value => value.Project)
            .SingleOrDefaultAsync(value => value.Id == sprintId && value.Project.CompanyId == actor.CompanyId)
            ?? throw new InvalidOperationException("Спринт не знайдено.");
        var items = await db.WorkItems.AsNoTracking()
            .Where(item => item.SprintId == sprint.Id)
            .Include(item => item.Assignee)
            .Include(item => item.TimeEntries).ThenInclude(entry => entry.User)
            .OrderBy(item => item.Id).ToListAsync();
        await transaction.CommitAsync();

        var entries = items.SelectMany(item => item.TimeEntries.Select(entry => (Item: item, Entry: entry)))
            .OrderBy(record => record.Entry.LoggedAt).ThenBy(record => record.Entry.Id).ToArray();

        using var book = new XLWorkbook();
        var tasks = Sheet(book, sprint, "Завдання",
            ("ID", 9), ("Завдання", 42), ("Виконавець", 25), ("Статус", 15),
            ("Оцінка, год", 16), ("Факт, год", 16), ("Факт − оцінка, год", 22));
        var row = 5;
        foreach (var item in items)
        {
            tasks.Cell(row, 1).Value = item.Id;
            tasks.Cell(row, 2).Value = item.Title;
            tasks.Cell(row, 3).Value = item.Assignee?.DisplayName ?? "";
            tasks.Cell(row, 4).Value = item.Status.ToString();
            tasks.Cell(row, 5).Value = item.EstimatedHours;
            tasks.Cell(row, 6).Value = item.LoggedHours;
            tasks.Cell(row, 7).Value = item.LoggedHours - item.EstimatedHours;
            row++;
        }
        var fact = entries.Sum(record => record.Entry.Hours);
        var estimate = items.Sum(item => item.EstimatedHours);
        tasks.Cell(row, 2).Value = "Разом";
        tasks.Cell(row, 5).Value = estimate;
        tasks.Cell(row, 6).Value = fact;
        tasks.Cell(row, 7).Value = fact - estimate;
        tasks.Range(row, 1, row, 7).Style.Font.Bold = true;
        tasks.Range(5, 5, row, 7).Style.NumberFormat.Format = "0.00";

        var team = Sheet(book, sprint, "Команда",
            ("ID", 9), ("Учасник", 25), ("Записів", 12), ("Факт, год", 16));
        row = 5;
        foreach (var group in entries.GroupBy(record => record.Entry.UserId).OrderBy(group => group.Key))
        {
            team.Cell(row, 1).Value = group.Key;
            team.Cell(row, 2).Value = group.First().Entry.User.DisplayName;
            team.Cell(row, 3).Value = group.Count();
            team.Cell(row, 4).Value = group.Sum(record => record.Entry.Hours);
            row++;
        }
        team.Cell(row, 2).Value = "Разом";
        team.Cell(row, 3).Value = entries.Length;
        team.Cell(row, 4).Value = fact;
        team.Range(row, 1, row, 4).Style.Font.Bold = true;
        team.Range(5, 4, row, 4).Style.NumberFormat.Format = "0.00";

        var logs = Sheet(book, sprint, "Записи часу",
            ("Дата й час", 22), ("Учасник", 25), ("ID завдання", 14),
            ("Завдання", 42), ("Години", 12), ("Коментар", 38));
        row = 5;
        foreach (var (item, entry) in entries)
        {
            logs.Cell(row, 1).Value = entry.LoggedAt;
            logs.Cell(row, 1).Style.DateFormat.Format = "dd.mm.yyyy hh:mm";
            logs.Cell(row, 2).Value = entry.User.DisplayName;
            logs.Cell(row, 3).Value = item.Id;
            logs.Cell(row, 4).Value = item.Title;
            logs.Cell(row, 5).Value = entry.Hours;
            logs.Cell(row, 5).Style.NumberFormat.Format = "0.00";
            logs.Cell(row, 6).Value = entry.Note;
            row++;
        }

        using var stream = new MemoryStream();
        book.SaveAs(stream, validate: true, evaluateFormulae: false);
        return stream.ToArray();
    }

    private static IXLWorksheet Sheet(XLWorkbook book, Sprint sprint, string name,
        params (string Title, double Width)[] columns)
    {
        var sheet = book.Worksheets.Add(name);
        sheet.Range(1, 1, 1, columns.Length).Merge();
        sheet.Cell(1, 1).Value = $"{sprint.Project.Name} / {sprint.Name}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 15;
        sheet.Range(2, 1, 2, columns.Length).Merge();
        sheet.Cell(2, 1).Value = $"{sprint.StartDate:dd.MM.yyyy} – {sprint.EndDate:dd.MM.yyyy}";
        for (var index = 0; index < columns.Length; index++)
        {
            var (title, width) = columns[index];
            sheet.Cell(4, index + 1).Value = title;
            sheet.Column(index + 1).Width = width;
        }
        var header = sheet.Range(4, 1, 4, columns.Length);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1C3052");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(4);
        return sheet;
    }
}
