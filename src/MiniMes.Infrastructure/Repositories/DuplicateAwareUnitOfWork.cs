using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Common;

namespace MiniMes.Infrastructure.Repositories;

/// <summary>DB 마다 다른 오류 번호를 앱이 아는 예외로 바꾼다.</summary>
public class DuplicateAwareUnitOfWork(EfUnitOfWork inner) : IUnitOfWork
{
    private const int PrimaryKeyViolation = 1555;       // SQLite
    private const int UniqueViolation = 2067;
    private const int SqlPrimaryKeyViolation = 2627;    // SQL Server
    private const int SqlUniqueViolation = 2601;
    private const int SqlDeadlock = 1205;

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await inner.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex.GetBaseException() is SqliteException
                                       { SqliteExtendedErrorCode: PrimaryKeyViolation or UniqueViolation }
                                   or SqlException { Number: SqlPrimaryKeyViolation or SqlUniqueViolation })
        {
            throw new DuplicateKeyException(ex);
        }
        catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: SqlDeadlock })
        {
            // 서로 기다리다 이쪽이 취소됐다. 저장된 것이 없으므로 처음부터 다시 하면 된다.
            throw new DbUpdateConcurrencyException("교착 상태로 저장이 취소되었습니다.", ex);
        }
    }
}
