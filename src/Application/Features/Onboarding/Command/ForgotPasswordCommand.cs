using Application.EmailManagerr;
using Domain.Dtos;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Onboarding.Command
{
    public class ForgotPasswordCommand : IRequest<BaseResponse>
    {
        [EmailAddress]
        public string Email { get; set; }
    }

    public class ForgotPasswordCommandHandler : IRequestHandler<ForgotPasswordCommand, BaseResponse>
    {
        private readonly IUnitOfworkRepository _unitOfWorkRepo;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly EmailManager _emailManager;

        public ForgotPasswordCommandHandler(UserManager<ApplicationUser> userManager, 
            IUnitOfworkRepository unitOfWorkRepo,
            EmailManager emailManager)
        {
            _unitOfWorkRepo = unitOfWorkRepo;
            _userManager = userManager;
            _emailManager = emailManager;
        }

        public async Task<BaseResponse> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByEmailAsync(request.Email);

                if (user == null)
                {

                    Log.Error("User with email {Email} not found.", request.Email);
                    return new BaseResponse
                    {
                        success = false,
                        message = "User with the provided email does not exist."
                    };
                }
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                // Here you would typically send the token to the user's email address.
                // For demonstration purposes, we'll just return the token in the response.
                await _emailManager.SendPasswordResetToken(token, user);

                return new BaseResponse
                {
                    success = true,
                    message = $"Password reset token generated successfully. Token: {token}"
                };

            }
            catch(Exception ex)
            {
                return new BaseResponse
                {
                    success = false,
                    message = ex.Message
                };
            }
        }

    }
}