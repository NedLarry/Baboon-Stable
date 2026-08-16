using Application.Common.Helpers;
using Application.Common.Mapping;
using Domain.Dtos;
using Domain.Enums;
using Domain.Permissions;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Services
{
    public interface ILoanFundingService
    {
        /// <summary>
        /// Moves the principal from the lender's wallet to the borrower's and marks the loan
        /// disbursed. <paramref name="requireApproved"/> is what separates the one-call
        /// marketplace flow from the legacy approve-then-disburse pair.
        /// </summary>
        Task<(bool Success, string Message, FundedLoanDto? Loan)> FundAsync(
            long loanId,
            string lenderUserId,
            bool requireApproved,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// The single place a loan gets funded. Two endpoints reach it, and both must debit the
    /// lender - the original disburse handler credited the borrower without taking the money
    /// from anywhere, which created it.
    /// </summary>
    public class LoanFundingService : ILoanFundingService
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IWalletLedgerService _ledger;
        private readonly UserManager<ApplicationUser> _userManager;

        public LoanFundingService(
            IUnitOfworkRepository unitOfWork,
            IWalletLedgerService ledger,
            UserManager<ApplicationUser> userManager)
        {
            _unitOfWork = unitOfWork;
            _ledger = ledger;
            _userManager = userManager;
        }

        public async Task<(bool Success, string Message, FundedLoanDto? Loan)> FundAsync(
            long loanId,
            string lenderUserId,
            bool requireApproved,
            CancellationToken cancellationToken = default)
        {
            var lender = await _userManager.FindByIdAsync(lenderUserId);
            if (lender is null)
            {
                return (false, "User not found", null);
            }

            if (!await _userManager.IsInRoleAsync(lender, Roles.Loaner))
            {
                return (false, "Only a Loaner can fund a loan request.", null);
            }

            var loan = await _unitOfWork.LoanRequestRepository
                .GetAllQuery()
                .Include(l => l.User)
                .FirstOrDefaultAsync(l => l.Id == loanId, cancellationToken);

            if (loan is null)
            {
                return (false, "Loan request not found", null);
            }

            if (loan.UserId == lender.Id)
            {
                return (false, "You cannot fund your own loan request.", null);
            }

            var allowed = requireApproved
                ? loan.Status == LoanApprovalStatus.Approved
                : loan.Status is LoanApprovalStatus.Initiated or LoanApprovalStatus.Approved;

            if (!allowed)
            {
                return (false, requireApproved && loan.Status == LoanApprovalStatus.Initiated
                    ? "Approve this request before disbursing it."
                    : $"This request is already {loan.Status}.", null);
            }

            // A loan already claimed by another lender must not be taken over by a second one.
            if (!string.IsNullOrWhiteSpace(loan.ApprovedByUserId) && loan.ApprovedByUserId != lender.Id)
            {
                return (false, "Another lender has already taken this request.", null);
            }

            var lenderWallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == lender.Id);
            if (lenderWallet is null)
            {
                return (false, "Your wallet is not ready yet.", null);
            }

            var borrowerWallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == loan.UserId);
            if (borrowerWallet is null)
            {
                // The original handler returned success = true on this branch, so a failed
                // disbursement read to the client as a completed one.
                return (false, "The borrower's wallet is not ready yet.", null);
            }

            if (lenderWallet.Balance < loan.Amount)
            {
                return (false, $"Your wallet balance of {lenderWallet.Balance:N2} does not cover {loan.Amount:N2}.", null);
            }

            var reference = TransactionReference.ForDisbursement();
            var now = DateTime.UtcNow;

            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await _ledger.TransferAsync(
                    lenderWallet,
                    borrowerWallet,
                    loan.Amount,
                    WalletTransactionType.Disbursement,
                    reference,
                    $"Loan #{loan.Id} disbursement",
                    loan.Id);

                loan.ApprovedBy = lender.Email;
                loan.ApprovedByUserId = lender.Id;
                loan.Status = LoanApprovalStatus.Disbursed;
                loan.DisbursedAt = now;
                loan.LastModifiedBy = lender.Email;
                loan.ModifiedAt = now;

                await _unitOfWork.LoanRequestRepository.UpdateAsync(loan);

                return await _unitOfWork.CommitAsync();
            }, cancellationToken);

            Log.Information("Loan {LoanId} funded by {Lender} for {Amount}, ref {Reference}",
                loan.Id, lender.Email, loan.Amount, reference);

            return (true, "Loan funded and disbursed successfully", loan.ToFundedDto(LoanMappings.FullName(loan.User)));
        }
    }
}
