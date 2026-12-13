using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Common;

namespace MiniMes.Infrastructure.Repositories;

/// <summary>DB 의 중복 키 오류를 Core 가 아는 예외로 바꾼다.</summary>
public class DuplicateAwareUnitOfWork(EfUnitOfWork inner) : IUnitOfWork
{
    private const int PrimaryKeyViolation = 1555;
    private const int UniqueViolation = 2067;

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await inner.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException
                                           { SqliteExtendedErrorCode: PrimaryKeyViolation or UniqueViolation })
        {
            throw new DuplicateKeyException(ex);
        }
    }
}
