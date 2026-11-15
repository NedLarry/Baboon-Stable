using Application.Common.Helpers;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Serilog;
using StrategicBaboon.Extensions;

namespace StrategicBaboon.Background.Services;

public interface IJobService
{
    /// <summary>
    /// Creates a sub account and application wallet
    /// when email has been verified after sign up
    /// </summary>
    /// <param name="emailAddress"></param>
    /// <returns></returns>
    Task CreateAccoutAndWalletAsync(ApplicationUser user);

    /// <summary>
    /// Check for users who has defaulted on payment past
    /// the GRACE period, one week
    /// </summary>
    /// <returns></returns>
    Task CheckForDefaultsAndAddToBlackListAsync();

    /// <summary>
    /// Sends email notifications - emailVerification, password verification
    /// to users waiting for either notification
    /// </summary>
    /// <param name="emailAddress"></param>
    /// <returns></returns>
    Task SendPendingEmailChecks(string emailAddress);
}

public class JobService : IJobService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    private readonly INombaApiService _nombaApiService;

    private readonly IUnitOfworkRepository _unitOfWorkRepository;

    public JobService(ApplicationDbContext _context, 
        UserManager<ApplicationUser> _userManager, 
        INombaApiService _nombaApiService,
        IUnitOfworkRepository _unitOfWorkRepository)
    {
        this._context = _context;
        this._userManager = _userManager;
        this._nombaApiService = _nombaApiService;
        this._unitOfWorkRepository = _unitOfWorkRepository;
    }
    public Task CheckForDefaultsAndAddToBlackListAsync()
    {
        throw new NotImplementedException();
    }

    public async Task CreateAccoutAndWalletAsync(ApplicationUser user)
    {
        Log.Information("Method {Method} running for user: {UserEmail}", nameof(CreateAccoutAndWalletAsync), user.Email);
        
        try
        {

            // The user id makes this safe to re-run: if a previous pass created the account but
            // crashed before saving the wallet, the provider returns that same account.
            var response = await _nombaApiService.CreateNombaVirtualAccountAsync(
                $"{user.FirstName} {user.LastName}", accountReference: user.Id, accountEmail: user.Email);

            if(response != null)
            {

                var walletAccount = new WalletAccount
                {
                    accountName = response.data.accountName,
                    bankAccountName = response.data.bankAccountName,
                    bankAccountNumber = response.data.bankAccountNumber,
                    callbackUrl = response.data.callbackUrl,
                    currency = response.data.currency,
                    accountRef = response.data.accountRef,
                    accountHolderId = response.data.accountHolderId,
                    bankName = response.data.bankName,
                    UserId = user.Id
                };

                Log.Information("WalletAccount object to be created for user: {UserEmail}, {@WalletAccount}", user.Email, walletAccount);

                await _context.Accounts.AddAsync(walletAccount);
                await _context.SaveChangesAsync();

                var wallet = new Wallet
                {
                    Balance = 0,
                    UserId = user.Id,
                    WalletIdentifier = response.data.bankAccountNumber,
                    WalletAccount = walletAccount
                };

                Log.Information("Wallet object to be created for user: {UserEmail}, {@Wallet}", user.Email, wallet);
                
                await _context.Wallets.AddAsync(wallet);
                await _context.SaveChangesAsync();

                user.WalletCreated = true;
                await _userManager.UpdateAsync(user);

                Log.Information("Method {Method} completed for user: {UserEmail}, account created successfully", nameof(CreateAccoutAndWalletAsync), user.Email);


            }
            
        }
        catch(Exception ex)
        {
            Log.Error(ex, "Error in {Method} for user {UserEmail}", nameof(CreateAccoutAndWalletAsync), user.Email);
            return;
        }
    }

    public Task SendPendingEmailChecks(string emailAddress)
    {
        throw new NotImplementedException();
    }
}