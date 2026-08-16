using Domain.Dtos;
using Domain.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Admin.Queries
{
    public class GetWalletsQuery : IRequest<BaseResponse<IReadOnlyList<AdminWalletDto>>>
    {
    }

    public class GetWalletsQueryHandler : IRequestHandler<GetWalletsQuery, BaseResponse<IReadOnlyList<AdminWalletDto>>>
    {
        private readonly ApplicationDbContext _context;

        public GetWalletsQueryHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<BaseResponse<IReadOnlyList<AdminWalletDto>>> Handle(GetWalletsQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var wallets = await _context.Wallets
                    .AsNoTracking()
                    .Select(w => new AdminWalletDto
                    {
                        Id = w.Id,
                        WalletIdentifier = w.WalletIdentifier,
                        Balance = w.Balance,
                        UserId = w.UserId,
                        UserEmail = w.User.Email,
                        BankName = w.WalletAccount.bankName,
                        BankAccountNumber = w.WalletAccount.bankAccountNumber,
                        CreatedAt = w.CreatedAt,
                    })
                    .OrderBy(w => w.UserEmail)
                    .ToListAsync(cancellationToken);

                return new BaseResponse<IReadOnlyList<AdminWalletDto>>
                {
                    success = true,
                    message = "Wallets retrieved successfully.",
                    data = wallets
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error retrieving wallets for admin");

                return new BaseResponse<IReadOnlyList<AdminWalletDto>>
                {
                    success = false,
                    message = "An error occurred while retrieving wallets."
                };
            }
        }
    }
}
