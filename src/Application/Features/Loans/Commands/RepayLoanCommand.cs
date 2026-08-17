using Application.Common.Behavior;
using Application.Common.Helpers;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Commands
{
    /// <summary>
    /// A borrower paying back, in full or in part. The repayment screen had no endpoint at all,
    /// which is why <see cref="LoanApprovalStatus.PendingRepayment"/> and
    /// <see cref="LoanApprovalStatus.Repaid"/> existed in the enum and nothing ever set them.
    /// </summary>
    public class RepayLoanCommand : IRequest<BaseResponse<RepaymentResultDto>>, IPinProtectedRequest, IAuditableRequest
    {
        public long LoanId { get; set; }

        /// <summary>Confirms the borrower authorised this. Checked before the handler runs.</summary>
        public string? TransactionPin { get; set; }

        public string AuditAction => "Loan.Repay";

        public string? AuditEntityType => nameof(Domain.Persistence.Entities.LoanRequest);

        public string? AuditEntityId => LoanId.ToString();

        public decimal? AuditAmount => Amount;

        /// <summary>
        /// Leave null to settle the loan in full. The client offers "full" or a custom amount;
        /// null is how it says "full" without having to trust its own arithmetic.
        /// </summary>
        public decimal? Amount { get; set; }
    }

    public class RepayLoanCommandHandler : IRequestHandler<RepayLoanCommand, BaseResponse<RepaymentResultDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly IWalletLedgerService _ledger;

        public RepayLoanCommandHandler(
            IUnitOfworkRepository unitOfWork,
            IUserContext userContext,
            IWalletLedgerService ledger)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _ledger = ledger;
        }

        public async Task<BaseResponse<RepaymentResultDto>> Handle(RepayLoanCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var borrowerId = _userContext.UserId;

                var loan = await _unitOfWork.LoanRequestRepository
                    .GetAllQuery()
                    .FirstOrDefaultAsync(l => l.Id == request.LoanId, cancellationToken);

                if (loan is null)
                {
                    return Failure("Loan not found");
                }

                if (loan.UserId != borrowerId)
                {
                    Log.Information("User {UserId} tried to repay loan {LoanId} that is not theirs", borrowerId, loan.Id);
                    return Failure("Loan not found");
                }

                if (!loan.Status.IsOutstanding())
                {
                    return Failure(loan.Status == LoanApprovalStatus.Repaid
                        ? "This loan is already settled."
                        : "This loan has not been disbursed yet.");
                }

                var outstanding = loan.OutstandingAmount;
                if (outstanding <= 0m)
                {
                    return Failure("There is nothing left to pay on this loan.");
                }

                // No amount means settle it. An amount is capped at the outstanding balance so a
                // fat-fingered payment cannot overpay a loan into a negative balance.
                var amount = decimal.Round(request.Amount ?? outstanding, 2);

                if (amount <= 0m)
                {
                    return Failure("Enter an amount greater than zero.");
                }

                if (amount > outstanding)
                {
                    return Failure($"That is more than the {outstanding:N2} outstanding on this loan.");
                }

                var borrowerWallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == borrowerId);
                if (borrowerWallet is null)
                {
                    return Failure("Your wallet is not ready yet.");
                }

                if (borrowerWallet.Balance < amount)
                {
                    return Failure($"Your wallet balance of {borrowerWallet.Balance:N2} does not cover {amount:N2}. Fund your wallet and try again.");
                }

                if (string.IsNullOrWhiteSpace(loan.ApprovedByUserId))
                {
                    return Failure("This loan has no lender on record, so it cannot be repaid yet.");
                }

                var lenderWallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == loan.ApprovedByUserId);
                if (lenderWallet is null)
                {
                    return Failure("The lender's wallet is unavailable. Please try again later.");
                }

                var reference = TransactionReference.ForRepayment();
                var settles = amount >= outstanding;
                var now = DateTime.UtcNow;

                await _unitOfWork.ExecuteInTransactionAsync(async () =>
                {
                    await _ledger.TransferAsync(
                        borrowerWallet,
                        lenderWallet,
                        amount,
                        WalletTransactionType.Repayment,
                        reference,
                        $"Loan #{loan.Id} repayment",
                        loan.Id);

                    loan.AmountRepaid += amount;
                    loan.Status = settles ? LoanApprovalStatus.Repaid : LoanApprovalStatus.PendingRepayment;
                    loan.RepaidAt = settles ? now : null;
                    loan.LastModifiedBy = _userContext.Email;
                    loan.ModifiedAt = now;

                    await _unitOfWork.LoanRequestRepository.UpdateAsync(loan);

                    return await _unitOfWork.CommitAsync();
                }, cancellationToken);

                Log.Information("Loan {LoanId} repaid {Amount} by {Email}, ref {Reference}, settled: {Settled}",
                    loan.Id, amount, _userContext.Email, reference, settles);

                return new BaseResponse<RepaymentResultDto>
                {
                    success = true,
                    message = settles ? "Loan repaid in full." : "Repayment received.",
                    data = new RepaymentResultDto
                    {
                        LoanId = loan.Id,
                        Reference = reference,
                        AmountPaid = amount,
                        AmountRepaid = loan.AmountRepaid,
                        OutstandingAmount = loan.OutstandingAmount,
                        WalletBalance = borrowerWallet.Balance,
                        Status = loan.Status,
                        IsSettled = settles,
                    }
                };
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Log.Warning(ex, "Concurrent wallet update while repaying loan {LoanId}", request.LoanId);

                return Failure("That wallet was being used by another payment. Please try again.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "An error occured repaying loan {LoanId}: {@err}", request.LoanId, ex.Message);

                return Failure("error occured processing your repayment");
            }
        }

        private static BaseResponse<RepaymentResultDto> Failure(string message) =>
            new() { success = false, message = message };
    }
}
