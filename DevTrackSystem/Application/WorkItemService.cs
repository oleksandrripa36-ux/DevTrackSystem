using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Application;

public sealed class WorkItemService(DevTrackDbContext db)
{
    public Task<List<Project>> GetProjectsAsync(int companyId) => db.Projects.Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToListAsync();
    public Task<List<Sprint>> GetSprintsAsync(int projectId) => db.Sprints.Where(x => x.ProjectId == projectId).OrderByDescending(x => x.StartDate).ToListAsync();
    public Task<List<WorkItem>> GetItemsAsync(int sprintId) => db.WorkItems.Where(x => x.SprintId == sprintId)
        .Include(x => x.Assignee).Include(x => x.TimeEntries).OrderByDescending(x => x.Priority).ThenBy(x => x.Title).ToListAsync();
    public Task<WorkItem?> GetItemAsync(int id) => db.WorkItems.Include(x => x.Attachments).Include(x => x.TimeEntries).FirstOrDefaultAsync(x => x.Id == id);

    public async Task CreateProjectAndSprintAsync(int companyId, string projectName, string sprintName)
    {
        var project = new Project { CompanyId = companyId, Name = projectName.Trim(), Description = "" };
        project.Sprints.Add(new Sprint { Name = sprintName.Trim(), StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(14) });
        db.Projects.Add(project);
        await db.SaveChangesAsync();
    }

    public async Task SaveAsync(WorkItem item, AppUser actor)
    {
        if (item.Id == 0 && actor.Role != UserRole.ProjectManager)
            throw new InvalidOperationException("Створювати завдання може лише Project Manager.");
        if (actor.Role == UserRole.QA && item.Status == WorkStatus.Done)
        {
            var previous = db.Entry(item).Property(x => x.Status).OriginalValue;
            if (previous != WorkStatus.InTesting && previous != WorkStatus.Done)
                throw new InvalidOperationException("Завдання спочатку має бути передане розробником у In Testing.");
        }
        if (actor.Role == UserRole.ProjectManager)
        {
            if (item.Status == WorkStatus.Done) throw new InvalidOperationException("Закривати завдання може лише QA.");
        }
        else if (actor.Role == UserRole.Developer)
        {
            if (item.Status == WorkStatus.Done) throw new InvalidOperationException("Разработчик не может закрыть задачу. Передайте её в In Testing.");
            if (item.Status is not (WorkStatus.InProgress or WorkStatus.InTesting)) throw new InvalidOperationException("Разработчик может установить только In Progress или In Testing.");
            item.AssigneeId = actor.Id;
        }
        else if (actor.Role == UserRole.QA)
        {
            if (item.Status != WorkStatus.Done) throw new InvalidOperationException("QA может переводить задачу только в Done после проверки.");
        }
        if (item.Id == 0) db.WorkItems.Add(item);
        await db.SaveChangesAsync();
    }

    public async Task LogTimeAsync(int workItemId, AppUser user, double hours, string note)
    {
        if (hours <= 0 || hours > 24) throw new ArgumentOutOfRangeException(nameof(hours), "Введите от 0,1 до 24 часов.");
        db.TimeEntries.Add(new TimeEntry { WorkItemId = workItemId, UserId = user.Id, Hours = hours, Note = note.Trim(), LoggedAt = DateTime.Now });
        await db.SaveChangesAsync();
    }

    public async Task AddAttachmentAsync(WorkItem item, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var contentType = ext switch { ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".bmp" => "image/bmp", _ => "image/png" };
        item.Attachments.Add(new Attachment { FileName = Path.GetFileName(path), ContentType = contentType, Data = await File.ReadAllBytesAsync(path) });
        await db.SaveChangesAsync();
    }
}
