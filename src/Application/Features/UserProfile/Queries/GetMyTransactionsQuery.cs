using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.UserProfile.Queries
{
    /// <summary>The caller's wallet statement, newest first.</summary>
    public class GetMyTransactionsQuery : IRequest<BaseResponse<WalletTransactionDto[]>>
    {
        /// <summary>Caps the page so a long-lived account cannot return its whole history at once.</summary>
        public int Take { get; set; } = 50;
    }

    public class GetMyTransactionsQueryHandler : IRequestHandler<GetMyTransactionsQuery, BaseResponse<WalletTransactionDto[]>>
    {
        private const int MaxTake = 200;

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public GetMyTransactionsQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse<WalletTransactionDto[]>> Handle(GetMyTransactionsQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var userId = _userContext.UserId;
                var take = Math.Clamp(request.Take, 1, MaxTake);

                var transactions = await _unitOfWork.WalletTransactionRepository
                    .GetAllQuery()
                    .Include(t => t.FromUser)
                    .Include(t => t.ToUser)
                    // Matched on user id. These columns used to be filtered by email, against a
                    // foreign key that stores ids - so the statement came back empty.
                    .Where(t => t.FromUserId == userId || t.ToUserId == userId)
                    .OrderByDescending(t => t.CreatedAt)
                    .Take(take)
                    .ToListAsync(cancellationToken);

                return new BaseResponse<WalletTransactionDto[]>
                {
                    success = true,
                    message = "Transactions retrieved successfully",
                    data = transactions.Select(t => t.ToDto(userId)).ToArray()
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetMyTransactionsQueryHandler: {@error}", ex.Message);

                return new BaseResponse<WalletTransactionDto[]>
                {
                    success = false,
                    message = "An error occurred while retrieving your transactions"
                };
            }
        }
    }
}
