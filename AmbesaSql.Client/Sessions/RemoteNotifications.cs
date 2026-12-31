using System.Runtime.CompilerServices;
using AmbesaSql.Client.Connections;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// ReadNotificationsAsync remotely: the NOTIFICATION messages of the connection of the session as they arrive,
/// with a PING every Keepalive seconds while they are read, so that neither IdleTimeoutSeconds nor a load balancer cuts a session that only
/// listens. It ends with its token, as locally, without an error when the session is disposed, and with the error that closed the connection.
/// </summary>
internal static class RemoteNotifications
{
    public static async IAsyncEnumerable<Notification> ReadAsync(Func<Task<ClientConnection>> connecting, TimeSpan keepalive, CancellationToken disposing,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ClientConnection connection = await connecting();
        using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, disposing);
        Task pinging = PingAsync(connection, keepalive, reading.Token);
        try
        {
            Notification? next = await NextAsync(connection, reading.Token, cancellationToken);
            while(next is not null)
            {
                yield return next;
                next = await NextAsync(connection, reading.Token, cancellationToken);
            }
        }
        finally
        {
            reading.Cancel();
            await pinging;
        }
    }

    /// <summary>The next notification, or null when the session was disposed; the token of the program cancels as locally.</summary>
    private static async Task<Notification?> NextAsync(ClientConnection connection, CancellationToken reading, CancellationToken cancellationToken)
    {
        Notification? next;
        try
        {
            next = await connection.ReadNotificationAsync(reading);
        }
        catch(OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            next = null;
        }
        return next;
    }

    /// <summary>A PING every Keepalive while the notifications are read; a connection that closes ends it, and the reading gives its error.</summary>
    private static async Task PingAsync(ClientConnection connection, TimeSpan keepalive, CancellationToken reading)
    {
        try
        {
            while(!reading.IsCancellationRequested)
            {
                await Task.Delay(keepalive, reading);
                await connection.PingAsync(reading);
            }
        }
        catch(Exception ended) when (ended is OperationCanceledException or AmbesaSqlException)
        {
        }
    }
}
