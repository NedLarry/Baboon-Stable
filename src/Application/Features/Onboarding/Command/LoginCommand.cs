using Application.Auth;
using Application.Common.Behavior;
using Domain.Dtos;
using FluentValidation;
using MediatR;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Onboarding.Command
{
    public class LoginCommand : IRequest<BaseResponse<LoginResponseDto>>, IAuditableRequest
    {
        public string AuditAction => "Account.Login";

        [EmailAddress]
        public string email { get; set; }

        public string password { get; set; }
    }

    public class LoginCommandHandler : IRequestHandler<LoginCommand, BaseResponse<LoginResponseDto>>
    {
        private readonly AuthenticationManager _authManager;

        public LoginCommandHandler(AuthenticationManager authManager)
        {
            _authManager = authManager;
        }

        public async Task<BaseResponse<LoginResponseDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
        {

            try
            {
                var isUserValid = await _authManager.ValidateUser(request.email, request.password);

                if (!isUserValid)
                    return new BaseResponse<LoginResponseDto> { success = false, message = "Invalid credentials entered" };

                // if(!await _authManager.UserEmailConfirmed())
                // {
                //     return await _authManager.SendEmailVerificationOtp();
                // }

                var response = await _authManager.CreateLoginToken();

                return new BaseResponse<LoginResponseDto> { success = true, message = "request success", data = response };
            }
            catch (Exception ex)
            {
                return new BaseResponse<LoginResponseDto> { success = false, message = "an error occured" };
            }
        }
    }
}
