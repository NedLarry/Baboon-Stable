using Application.Auth;
using Application.Services.interfaces;
using Domain.Dtos;
using MediatR;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Onboarding.Command
{
    public class RefreshTokenCommand : IRequest<BaseResponse<LoginResponseDto>>
    {
        public string RefreshToken { get; set; }
    }

    public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, BaseResponse<LoginResponseDto>>
    {
        private readonly AuthenticationManager _authManager;
        private readonly IUserContext _userContext;
        public RefreshTokenCommandHandler(AuthenticationManager authManager,
            IUserContext userContext)
        {
            _authManager = authManager;
            _userContext = userContext;
        }

        public async Task<BaseResponse<LoginResponseDto>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
        {

            try
            {
                var userId = _userContext.UserId;
                var user = await _authManager.ValidateRefreshToken(userId, request.RefreshToken);
                if (user is null)
                    return new BaseResponse<LoginResponseDto> { success = false, message = "Refresh token is invalid" };

                var response = await _authManager.CreateToken(user);

                return new BaseResponse<LoginResponseDto> { success = true, message = "request success", data = response };
            }
            catch (Exception ex)
            {
                Log.Error("Error at RefreshTokenCommandHandler: {@error}", ex);
                return new BaseResponse<LoginResponseDto> { success = false, message = "an error occured" };
            }
        }
    }
}
