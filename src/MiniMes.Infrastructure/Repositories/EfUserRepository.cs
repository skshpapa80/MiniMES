using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Users;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Infrastructure.Repositories;

public class EfUserRepository(MesDbContext db) : IUserRepository
{
    public Task<User?> FindAsync(string userId, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(x => x.UserId == userId, ct);

    public async Task AddAsync(User user, CancellationToken ct = default) => await db.Users.AddAsync(user, ct);
}
