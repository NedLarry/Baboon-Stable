using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System.ComponentModel.DataAnnotations;

namespace Application.Features.UserProfile.Queries
{
    public class GetAccountDetailsByEmailQuery : IRequest<BaseResponse<AccountDetailsDto>>
    {
        [EmailAddress]
        public string EmailAddress { get; set; }
    }

    public class GetAccountDetailsByEmailHandler : IRequestHandler<GetAccountDetailsByEmailQuery, BaseResponse<AccountDetailsDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        public GetAccountDetailsByEmailHandler(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }
        public async Task<BaseResponse<AccountDetailsDto>> Handle(GetAccountDetailsByEmailQuery request, CancellationToken cancellationToken)
        {
            var theUser = await _userManager.FindByEmailAsync(request.EmailAddress);

            if (theUser is null)
            {
                Log.Information($"User with email {request.EmailAddress} not found.");
                return new BaseResponse<AccountDetailsDto>
                {
                    success = false,
                    message = "User not found.",
                    data = null
                };
            }

            var accountDetails = new AccountDetailsDto
            {
                FirstName = theUser.FirstName,
                LastName = theUser.LastName,
                Email = theUser.Email
            };

            return new BaseResponse<AccountDetailsDto>
            {
                success = true,
                message = "Account details retrieved successfully.",
                data = accountDetails
            };
        }
    }
}
