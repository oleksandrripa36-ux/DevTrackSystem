using System.Security.Cryptography;
using System.Text;
using DevTrackSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Infrastructure;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(DevTrackDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        if (await db.Companies.AnyAsync()) return;

        var company = new Company { Name = "DevTrack Demo Company" };
        db.Companies.Add(company);
        db.Users.AddRange(
            User("pm", "Олена Менеджер", UserRole.ProjectManager, company),
            User("dev", "Андрій Розробник", UserRole.Developer, company),
            User("qa", "Марія Тестувальник", UserRole.QA, company));
        var project = new Project { Name = "DevTrack Web", Description = "Демонстраційний проєкт розробки ПЗ", Company = company };
        var sprint = new Sprint { Name = "Спринт 1", StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(14), Project = project };
        db.WorkItems.AddRange(
            new WorkItem { Title = "Створити форму входу", Type = WorkItemType.Feature, Priority = WorkPriority.High, Status = WorkStatus.InProgress, EstimatedHours = 8, DescriptionRtf = Rtf("Реалізувати автентифікацію користувачів."), Sprint = sprint },
            new WorkItem { Title = "Виправити помилку валідації", Type = WorkItemType.Bug, Priority = WorkPriority.Blocker, Status = WorkStatus.ToDo, EstimatedHours = 3, DescriptionRtf = Rtf("Кроки відтворення: 1. Відкрити форму. 2. Надіслати порожні дані. Очікуваний результат: показати повідомлення."), Sprint = sprint });
        await db.SaveChangesAsync();
    }

    private static AppUser User(string login, string name, UserRole role, Company company) =>
        new() { UserName = login, DisplayName = name, Role = role, PasswordHash = Hash("devtrack123"), Company = company };

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Rtf(string text) => "{\\rtf1\\ansi " + text.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}") + "}";
}
