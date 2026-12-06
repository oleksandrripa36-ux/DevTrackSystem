using DevTrackSystem.Domain;
using DevTrackSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Application;

public sealed class AuthService(DevTrackDbContext db)
{
    public Task<AppUser?> LoginAsync(string login, string password) =>
        db.Users.Include(x => x.Company).FirstOrDefaultAsync(x => x.UserName == login && x.PasswordHash == DatabaseInitializer.Hash(password));
}
