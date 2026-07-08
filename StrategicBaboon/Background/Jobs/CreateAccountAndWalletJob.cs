using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

public class CreateAccountAndWalletJob : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public CreateAccountAndWalletJob(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        new Timer(async _ =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var jobService = scope.ServiceProvider.GetRequiredService<IJobService>();
            var _userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var usersToCreateWalletFor = await _userManager.Users.Where(u => u.WalletCreated == false).ToListAsync();

            foreach (var user in usersToCreateWalletFor)
            {
                //Task.Run(async () => await jobService.CreateAccoutAndWalletAsync(user.Email), stoppingToken);
                await jobService.CreateAccoutAndWalletAsync(user);
            }
        //}, null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        }, null, TimeSpan.Zero, TimeSpan.FromMinutes(10));
    }
}