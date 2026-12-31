using System.Runtime.CompilerServices;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// QueryJsonStreamAsync remotely: nothing is sent until the first block is asked for; each block comes with the outputNames
/// of STATEMENT, as it arrives; leaving before the end sends CLOSE. Asking for the next block with the token cancelled stops, as locally: the blocks still
/// to come are dropped and the error is that of the statement, or QueryCanceledException when it had already ended.
/// </summary>
internal static class RemoteQueryStream
{
    public static async IAsyncEnumerable<SqlRowsJson> BlocksAsync(RemoteDatabaseSession session, string sql, object? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        RemoteRowStream stream = await session.StartStreamAsync(sql, parameters, cancellationToken);
        try
        {
            string? block = await session.NextBlockAsync(stream);
            while(block is not null)
            {
                if(cancellationToken.IsCancellationRequested)
                    await ThrowCancelledAsync(session, stream);
                yield return new SqlRowsJson(block, stream.OutputNames);
                if(cancellationToken.IsCancellationRequested)
                    await ThrowCancelledAsync(session, stream);
                block = await session.NextBlockAsync(stream);
            }
        }
        finally
        {
            await session.EndStreamAsync(stream);
        }
    }

    /// <summary>Reads to the end of the cancelled request, whose statement gives its 57014, so that the connection is ready for the next call.</summary>
    private static async Task ThrowCancelledAsync(RemoteDatabaseSession session, RemoteRowStream stream)
    {
        string? dropped = await session.NextBlockAsync(stream);
        while(dropped is not null)
            dropped = await session.NextBlockAsync(stream);
        throw new QueryCanceledException();
    }
}
