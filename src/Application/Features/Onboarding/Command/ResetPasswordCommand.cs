using Application.Emails;
using Application.Common.Behavior;
using Domain.Dtos;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Onboarding.Command
{
    public class ResetPasswordCommand : IRequest<BaseResponse>, IAuditableRequest
    {
        public string AuditAction => "Account.ResetPassword";

        public string Email { get; set; }

        public string NewPassword { get; set; }

        public string ConfirmPassword { get; set; }

        public string Token { get; set; }

    }

    public class ResetPasswordCommandHandler : IRequestHandler<ResetPasswordCommand, BaseResponse>
    {
        private readonly IUnitOfworkRepository _unitOfWorkRepo;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailManager _emailManager;

        public ResetPasswordCommandHandler(UserManager<ApplicationUser> userManager,
            IUnitOfworkRepository unitOfWorkRepo,
            IEmailManager emailManager)
        {
            _unitOfWorkRepo = unitOfWorkRepo;
            _userManager = userManager;
            _emailManager = emailManager;
        }

        public async Task<BaseResponse> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
        {

            try
            {
                var user = await _userManager.FindByEmailAsync(request.Email);

                if (user == null)
                {
                    return new BaseResponse
                    {
                        success = false,
                        message = "User not found."
                    };
                }
                if (request.NewPassword != request.ConfirmPassword)
                {
                    return new BaseResponse
                    {
                        success = false,
                        message = "Passwords do not match."
                    };
                }

                var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);

                if (!result.Succeeded)
                {
                    return new BaseResponse
                    {
                        success = false,
                        message = "Password reset failed."
                    };
                }

                //Todo: send email notification for password reset success
                 await _emailManager.SendPasswordResetSuccessEmail(user);

                return new BaseResponse
                {
                    success = true,
                    message = "Password reset successful." 
                };

            }
            catch (Exception ex)
            {
                Log.Error($"An error occurred while resetting password for {request.Email}: {ex}");
                return new BaseResponse
                {
                    success = false,
                    message = "An error occurred. try again. "
                };
            }

        }
    }
}
