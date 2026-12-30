using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tidhold.Server.Tests;

/// <summary>Remembers the most rows one query on a table gave.</summary>
internal sealed class RowCountInterceptor(string table) : DbCommandInterceptor
{
    private int _most;

    public int Most => _most;

    public override InterceptionResult DataReaderClosing(DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
    {
        Count(command, eventData.ReadCount);
        return result;
    }

    public override ValueTask<InterceptionResult> DataReaderClosingAsync(DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
    {
        Count(command, eventData.ReadCount);
        return ValueTask.FromResult(result);
    }

    private void Count(DbCommand command, int reads)
    {
        if (command.CommandText.Contains($"FROM \"{table}\"", StringComparison.Ordinal))
        {
            // The last read finds no row.
            _most = Math.Max(_most, reads - 1);
        }
    }
}
