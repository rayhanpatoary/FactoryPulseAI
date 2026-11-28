using FactoryPulse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryPulse.Api.Persistence;

internal static class DatabaseCommand
{
    internal static async Task<int> RunAsync(IServiceProvider services, bool migrate)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<FactoryPulseDbContext>().Database;
        using var cancellation = new CancellationTokenSource();
        using var termination = System.Runtime.InteropServices.PosixSignalRegistration.Create(
            System.Runtime.InteropServices.PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                cancellation.Cancel();
            });
        if (migrate)
        {
            await database.MigrateAsync(cancellation.Token);
        }

        string[] pending = (await database.GetPendingMigrationsAsync(cancellation.Token)).ToArray();
        if (pending.Length == 0)
        {
            await Console.Out.WriteLineAsync("Database schema is up to date.");
            return 0;
        }

        await Console.Error.WriteLineAsync($"Pending migrations: {string.Join(", ", pending)}");
        return 1;
    }
}
