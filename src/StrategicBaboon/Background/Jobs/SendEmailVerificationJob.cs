using Application.Common.Helpers;
using Application.Services;
using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace StrategicBaboon.Background.Jobs;

/// <summary>
/// Sweeps every five minutes for users who have not confirmed their email and sends them
/// another verification link.
/// </summary>
/// <remarks>
/// The safety net behind the send at registration: if that one failed, bounced, or landed in
/// spam, this picks the user up within five minutes rather than leaving them stuck at a step
/// they cannot get past.
/// <para>
/// The sweep is frequent but the sending is not. <see cref="VerificationEmailSchedule"/> decides
/// who is actually due, backing off after each attempt and stopping altogether after
/// <see cref="VerificationEmailSchedule.MaximumSends"/>. Without that, a five-minute pass over
/// everyone unverified would mail the same person twelve times an hour indefinitely and get the
/// sending domain blacklisted.
/// </para>
/// </remarks>
public class SendEmailVerificationJob : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Cap per pass. A backlog is worked through over several passes rather than opening a
    /// thousand SMTP conversations in one, which reads as a spam run to any provider.
    /// </summary>
    private const int BatchSize = 50;

    private readonly IServiceScopeFactory _serviceScopeFactory;

    public SendEmailVerificationJob(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                try
                {
                    await SendPendingVerificationsAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A failed pass must not tear down the host - the next tick retries.
                    Log.Error(ex, "Error running {Job}", nameof(SendEmailVerificationJob));
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            Log.Information("{Job} stopping", nameof(SendEmailVerificationJob));
        }
    }

    private async Task SendPendingVerificationsAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var verificationService = scope.ServiceProvider.GetRequiredService<IEmailVerificationService>();

        var unverified = await userManager.Users
            .Where(u => !u.EmailConfirmed)
            .OrderBy(u => u.Id)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        if (unverified.Count == 0)
        {
            return;
        }

        var sent = 0;
        var skipped = 0;

        foreach (var user in unverified)
        {
            stoppingToken.ThrowIfCancellationRequested();

            // The service owns the schedule check, so the "is this address due" rule is the same
            // whether the send comes from here or from registration.
            if (await verificationService.SendIfDueAsync(user, stoppingToken))
            {
                sent++;
            }
            else
            {
                skipped++;
            }
        }

        Log.Information("{Job}: {Unverified} unverified, {Sent} sent, {Skipped} not yet due or exhausted",
            nameof(SendEmailVerificationJob), unverified.Count, sent, skipped);
    }
}
