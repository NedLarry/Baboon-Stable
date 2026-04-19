using Application.Features.Onboarding.Command;
using FluentValidation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Zedvance.Services.Identity.Application.Helpers;

namespace Application.Common.Validators
{
    public class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
    {
        public RegisterUserCommandValidator()
        {
            RuleFor(x => x.FirstName)
                .NotEmpty()
                .WithMessage("First name is required");

            RuleFor(x => x.LastName)
                .NotEmpty()
                .WithMessage("Last Name is required");

            RuleFor(x => x.Email)
                .NotEmpty().WithMessage("Email is required")
                .EmailAddress().WithMessage("Invalid email format");

            RuleFor(x => x.Password)
                .NotEmpty().WithMessage("Password is required");

            RuleFor(x => x.PhoneNumber)
                .NotEmpty().Must(PhoneNumberValidatorHelper.CustomerPhoneMustBeValid).WithMessage("Invalid mobile number");

            //RuleFor(x => x.BVN)
            //    .Length(11).WithMessage("BVN must be exactly 11 digits")
            //    .NotEmpty().WithMessage("BVN is required");

            //RuleFor(x => x.NIN)
            //    .Length(11).WithMessage("NIN must be exactly 11 digits")
            //    .NotEmpty().WithMessage("NIN is required");
        }
    }
}
