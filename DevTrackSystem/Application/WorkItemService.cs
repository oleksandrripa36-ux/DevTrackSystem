using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Application;

public sealed record WorkItemEdit(int? Id, int SprintId, string Title, WorkItemType Type,
    WorkPriority Priority, WorkStatus Status, string DescriptionRtf, double EstimatedHours);

public sealed class WorkItemService(string databasePath)
{
    public async Task<List<Project>> GetProjectsAsync(int companyId)
    {
        await using var db = new DevTrackDbContext(databasePath);
        return await db.Projects.AsNoTracking()
            .Where(project => project.CompanyId == companyId).OrderBy(project => project.Name).ToListAsync();
    }

    public async Task<List<Sprint>> GetSprintsAsync(int projectId, int companyId)
    {
        await using var db = new DevTrackDbContext(databasePath);
        return await db.Sprints.AsNoTracking()
            .Where(sprint => sprint.ProjectId == projectId && sprint.Project.CompanyId == companyId)
            .OrderByDescending(sprint => sprint.StartDate).ToListAsync();
    }

    public async Task<List<WorkItem>> GetItemsAsync(int sprintId, int companyId)
    {
        await using var db = new DevTrackDbContext(databasePath);
        return await CompanyItems(db, companyId).AsNoTracking().Where(item => item.SprintId == sprintId)
            .Include(item => item.Assignee).Include(item => item.TimeEntries)
            .OrderByDescending(item => item.Priority).ThenBy(item => item.Title).ToListAsync();
    }

    public async Task<WorkItem?> GetItemAsync(int id, int companyId)
    {
        await using var db = new DevTrackDbContext(databasePath);
        return await CompanyItems(db, companyId).AsNoTracking().Include(item => item.Attachments)
            .FirstOrDefaultAsync(item => item.Id == id);
    }

    public async Task CreateProjectAndSprintAsync(AppUser actor, string projectName, string sprintName)
    {
        if (actor.Role != UserRole.ProjectManager)
            throw new InvalidOperationException("Створювати проєкти та спринти може лише менеджер проєкту.");
        if (string.IsNullOrWhiteSpace(projectName) || string.IsNullOrWhiteSpace(sprintName))
            throw new ArgumentException("Заповніть назву проєкту та першого спринту.");

        var project = new Project { CompanyId = actor.CompanyId, Name = projectName.Trim() };
        var today = DateTime.Today;
        project.Sprints.Add(new Sprint { Name = sprintName.Trim(), StartDate = today, EndDate = today.AddDays(14) });
        await using var db = new DevTrackDbContext(databasePath);
        db.Projects.Add(project);
        await db.SaveChangesAsync();
    }

    public async Task<int> SaveAsync(WorkItemEdit edit, AppUser actor)
    {
        if (edit.Id is null && actor.Role != UserRole.ProjectManager)
            throw new InvalidOperationException("Створювати завдання може лише менеджер проєкту.");
        if (!Enum.IsDefined(edit.Status))
            throw new ArgumentException("Виберіть статус завдання.");

        await using var db = new DevTrackDbContext(databasePath);
        var item = edit.Id is int id
            ? await CompanyItems(db, actor.CompanyId).SingleOrDefaultAsync(value => value.Id == id)
                ?? throw new InvalidOperationException("Завдання не знайдено.")
            : new WorkItem { SprintId = edit.SprintId };

        ValidateStatus(actor.Role, item.Status, edit.Status);

        if (actor.Role == UserRole.ProjectManager)
        {
            if (string.IsNullOrWhiteSpace(edit.Title))
                throw new ArgumentException("Вкажіть назву завдання.");
            if (!Enum.IsDefined(edit.Type) || !Enum.IsDefined(edit.Priority) ||
                !double.IsFinite(edit.EstimatedHours) || edit.EstimatedHours is < 0 or > 1000)
                throw new ArgumentException("Перевірте тип, пріоритет та оцінку від 0 до 1000 годин.");

            item.Title = edit.Title.Trim();
            item.Type = edit.Type;
            item.Priority = edit.Priority;
            item.DescriptionRtf = edit.DescriptionRtf;
            item.EstimatedHours = edit.EstimatedHours;
        }

        if (edit.Id is null)
        {
            if (!await db.Sprints.AnyAsync(sprint => sprint.Id == edit.SprintId && sprint.Project.CompanyId == actor.CompanyId))
                throw new InvalidOperationException("Спринт не знайдено.");
            db.WorkItems.Add(item);
        }
        else if (actor.Role == UserRole.Developer)
        {
            item.AssigneeId = actor.Id;
        }

        item.Status = edit.Status;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new InvalidOperationException("Завдання вже змінено. Відкрийте картку повторно.", error);
        }
        return item.Id;
    }

    private static void ValidateStatus(UserRole role, WorkStatus previous, WorkStatus requested)
    {
        switch (role)
        {
            case UserRole.ProjectManager when requested != WorkStatus.Done:
            case UserRole.Developer when requested is WorkStatus.InProgress or WorkStatus.InTesting:
            case UserRole.QA when requested == WorkStatus.Done && previous is WorkStatus.InTesting or WorkStatus.Done:
                return;
            case UserRole.ProjectManager:
                throw new InvalidOperationException("Закривати завдання може лише тестувальник.");
            case UserRole.Developer:
                throw new InvalidOperationException("Розробник може встановити лише In Progress або In Testing.");
            case UserRole.QA:
                throw new InvalidOperationException("Тестувальник може закрити завдання після передачі в In Testing.");
            default:
                throw new InvalidOperationException("Невідома роль користувача.");
        }
    }

    public async Task LogTimeAsync(int workItemId, AppUser user, double hours, string note)
    {
        if (!double.IsFinite(hours) || hours is < 0.1 or > 24)
            throw new ArgumentOutOfRangeException(nameof(hours), "Введіть від 0,1 до 24 годин.");
        await using var db = new DevTrackDbContext(databasePath);
        await RequireCompanyItemAsync(db, workItemId, user.CompanyId);
        db.TimeEntries.Add(new TimeEntry
        {
            WorkItemId = workItemId, UserId = user.Id, Hours = hours, Note = note.Trim(), LoggedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
    }

    public async Task<int> AddAttachmentAsync(int workItemId, AppUser user, string path)
    {
        var contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => throw new ArgumentException("Виберіть зображення PNG, JPEG, GIF або BMP.")
        };
        await using var db = new DevTrackDbContext(databasePath);
        await RequireCompanyItemAsync(db, workItemId, user.CompanyId);
        db.Attachments.Add(new Attachment
        {
            WorkItemId = workItemId,
            FileName = Path.GetFileName(path),
            ContentType = contentType,
            Data = await File.ReadAllBytesAsync(path)
        });
        await db.SaveChangesAsync();
        return await db.Attachments.CountAsync(file => file.WorkItemId == workItemId);
    }

    private static IQueryable<WorkItem> CompanyItems(DevTrackDbContext db, int companyId) =>
        db.WorkItems.Where(item => item.Sprint.Project.CompanyId == companyId);

    private static async Task RequireCompanyItemAsync(DevTrackDbContext db, int id, int companyId)
    {
        if (!await CompanyItems(db, companyId).AnyAsync(item => item.Id == id))
            throw new InvalidOperationException("Завдання не знайдено.");
    }
}
