using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.UserProfile.Queries
{
    public class GetAccountDetailsByIdQuery : IRequest<BaseResponse<AccountDetailsDto>>
    {
        public string UserId { get; set; }
    }

    public class GetAccountDetailsByIdQueryHandler : IRequestHandler<GetAccountDetailsByIdQuery, BaseResponse<AccountDetailsDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        public GetAccountDetailsByIdQueryHandler(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }
        public async Task<BaseResponse<AccountDetailsDto>> Handle(GetAccountDetailsByIdQuery request, CancellationToken cancellationToken)
        {
            var theUser = await _userManager.FindByIdAsync(request.UserId);

            if (theUser is null)
            {
                Log.Information($"User with ID {request.UserId} not found.");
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
