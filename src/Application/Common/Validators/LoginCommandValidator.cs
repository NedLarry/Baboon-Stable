using Application.Features.Onboarding.Command;
using FluentValidation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Common.Validators
{
    public class LocginCommandValidator : AbstractValidator<LoginCommand>
    {
        public LocginCommandValidator()
        {
            RuleFor(x => x.email)
                .NotEmpty()
                .WithMessage("email is required");

            RuleFor(x => x.password)
                .NotEmpty()
                .WithMessage("password is required");
        }
    }
}
