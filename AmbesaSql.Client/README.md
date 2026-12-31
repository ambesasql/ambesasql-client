# AmbesaSql.Client

The .NET client of [AmbesaSQL®](https://ambesasql.com) Server, the SQL database that returns complete objects as nested JSON.

- The same interfaces, results and exceptions as the engine embedded in an application: moving to a server only changes the registration.
- Sessions, transactions, notifications (`LISTEN` and `NOTIFY`) and BLOBs.
- A connection pool, always over TLS.

```
dotnet add package AmbesaSql.Client
```

It needs .NET 11 and an AmbesaSQL® Server. The client is free: the license belongs to the server.

## With dependency injection

```csharp
builder.Services.AddAmbesaSqlClient("Host=db.example.com;Database=Shop;Username=ana;Password=...");
```

It registers `ISqlExecutor` and `IBlobStreams`, one session per scope, and `IAmbesaSqlDatabases` for the whole application.

## Without it

```csharp
using AmbesaSql.Client;
using AmbesaSql.Entities.Interfaces.SQL;
using AmbesaSql.Entities.Sql;

await using AmbesaSqlClient client = new AmbesaSqlClient("Host=db.example.com;Database=Shop;Username=ana;Password=...");
await using IDatabaseSession session = await client.OpenAsync();

IReadOnlyList<SqlStatementResult> result = await session.ExecuteAsync("SELECT * FROM Customers WHERE City = @city", new { city = "Girona" });
string customers = result[0].RowsJson ?? "[]";
```

If the server uses the certificate it makes itself, add its fingerprint to the connection string, with the key `Certificate Fingerprint`: the server shows it when it is installed.

The connection string, the errors and the pool are explained at <https://docs.ambesasql.com/client>.

## License

Its use is governed by the `EULA.txt` of the package. The source is visible in the [repository](https://github.com/ambesasql/ambesasql-client), under its own license.

© Sergi Ortiz Gómez. AmbesaSQL® is a registered trademark.
