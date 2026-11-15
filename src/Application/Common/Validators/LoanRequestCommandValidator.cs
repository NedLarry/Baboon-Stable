using Application.Features.Loans.Commands;
using Application.Features.Loans.Queries;
using Domain.Enums;
using FluentValidation;

namespace Application.Common.Validators
{
    /// <summary>
    /// The apply form's fields, checked on the way in. AmountToPayBack in particular now has
    /// somewhere to be stored, so it is worth insisting it makes sense.
    /// </summary>
    public class LoanRequestCommandValidator : AbstractValidator<LoanRequestCommand>
    {
        /// <summary>A loan has to be repayable at least a week out, and inside a year.</summary>
        private const int MinimumTermDays = 7;
        private const int MaximumTermDays = 365;

        public LoanRequestCommandValidator()
        {
            RuleFor(x => x.Amount)
                .GreaterThan(0).WithMessage("Enter how much you want to borrow")
                .LessThanOrEqualTo(LoanLimits.MaximumRequestAmount)
                .WithMessage($"You cannot request more than {LoanLimits.MaximumRequestAmount:N0} naira");

            RuleFor(x => x.AmountToPayBack)
                .GreaterThanOrEqualTo(x => x.Amount)
                .WithMessage("What you pay back cannot be less than what you borrow");

            RuleFor(x => x.PaybackDate)
                .Must(date => date.Date >= DateTime.UtcNow.Date.AddDays(MinimumTermDays))
                .WithMessage($"Pick a payback date at least {MinimumTermDays} days away")
                .Must(date => date.Date <= DateTime.UtcNow.Date.AddDays(MaximumTermDays))
                .WithMessage($"A loan cannot run longer than {MaximumTermDays} days");

            RuleFor(x => x.LoanType)
                .Must(LoanTypes.IsKnown)
                .WithMessage($"Loan type must be: {string.Join(", ", LoanTypes.All)}");

            RuleFor(x => x.LoanPurpose)
                .NotEmpty().WithMessage("Tell us what the loan is for")
                .MaximumLength(500).WithMessage("Keep the purpose under 500 characters");
        }
    }
}
