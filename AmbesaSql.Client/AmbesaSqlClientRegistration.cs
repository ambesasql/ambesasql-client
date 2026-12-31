using AmbesaSql.Client.ConnectionStrings;
using AmbesaSql.Client.Sessions;
using AmbesaSql.Entities.Interfaces.Blobs;
using Microsoft.Extensions.DependencyInjection;

namespace AmbesaSql.Client;

/// <summary>
/// Registers the client as AddAmbesaSql registers the engine: <see cref="AmbesaSqlClient"/> as the singleton
/// <see cref="IAmbesaSqlDatabases"/>, and one session per scope as its <see cref="ISqlExecutor"/> and <see cref="IBlobStreams"/>, which
/// connects on its first call. The connection string is read here: a wrong one is <see cref="InvalidConnectionStringException"/>.
/// </summary>
public static class AmbesaSqlClientRegistration
{
    public static IServiceCollection AddAmbesaSqlClient(this IServiceCollection services, string connectionString)
    {
        ClientSettings settings = ClientSettings.Parse(connectionString);
        services.AddSingleton(_ => new AmbesaSqlClient(settings));
        services.AddSingleton<IAmbesaSqlDatabases>(provider => provider.GetRequiredService<AmbesaSqlClient>());
        services.AddScoped(provider => provider.GetRequiredService<AmbesaSqlClient>().OpenOnFirstCall());
        services.AddScoped<ISqlExecutor>(provider => provider.GetRequiredService<RemoteDatabaseSession>());
        services.AddScoped<IBlobStreams>(provider => provider.GetRequiredService<RemoteDatabaseSession>());
        return services;
    }
}
