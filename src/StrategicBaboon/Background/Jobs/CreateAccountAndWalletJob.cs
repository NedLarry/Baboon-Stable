using StrategicBaboon.Background.Services;
using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace StrategicBaboon.Background.Jobs;

public class CreateAccountAndWalletJob : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _serviceScopeFactory;

    public CreateAccountAndWalletJob(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The timer has to stay referenced for as long as the job runs. The previous
        // implementation created a Timer without holding on to it, so it became eligible
        // for collection once ExecuteAsync returned and could stop firing after the first tick.
        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                try
                {
                    await CreatePendingWalletsAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A failed pass must not tear down the host - the next tick retries.
                    Log.Error(ex, "Error running {Job}", nameof(CreateAccountAndWalletJob));
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            Log.Information("{Job} stopping", nameof(CreateAccountAndWalletJob));
        }
    }

    private async Task CreatePendingWalletsAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var jobService = scope.ServiceProvider.GetRequiredService<IJobService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var usersToCreateWalletFor = await userManager.Users
            .Where(u => u.WalletCreated == false)
            .ToListAsync(stoppingToken);

        foreach (var user in usersToCreateWalletFor)
        {
            stoppingToken.ThrowIfCancellationRequested();

            await jobService.CreateAccoutAndWalletAsync(user);
        }
    }
}
