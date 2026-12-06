namespace DevTrackSystem.Domain;

public enum UserRole { ProjectManager, Developer, QA }
public enum WorkItemType { Feature, Bug }
public enum WorkPriority { Low, High, Blocker }
public enum WorkStatus { ToDo, InProgress, InTesting, Done }

public sealed class AppUser
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
}

public sealed class Company
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<AppUser> Users { get; set; } = [];
    public List<Project> Projects { get; set; } = [];
}

public sealed class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public List<Sprint> Sprints { get; set; } = [];
}

public sealed class Sprint
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public List<WorkItem> WorkItems { get; set; } = [];
}

public sealed class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public WorkItemType Type { get; set; }
    public WorkPriority Priority { get; set; }
    public WorkStatus Status { get; set; }
    public string DescriptionRtf { get; set; } = "";
    public double EstimatedHours { get; set; }
    public int SprintId { get; set; }
    public Sprint Sprint { get; set; } = null!;
    public int? AssigneeId { get; set; }
    public AppUser? Assignee { get; set; }
    public List<TimeEntry> TimeEntries { get; set; } = [];
    public List<Attachment> Attachments { get; set; } = [];
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public double LoggedHours => TimeEntries.Sum(x => x.Hours);
}

public sealed class TimeEntry
{
    public int Id { get; set; }
    public double Hours { get; set; }
    public string Note { get; set; } = "";
    public DateTime LoggedAt { get; set; }
    public int WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
}

public sealed class Attachment
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "image/png";
    public byte[] Data { get; set; } = [];
    public int WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
}
