using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Admin.Queries
{
    public class GetUsersQuery : IRequest<BaseResponse<IReadOnlyList<AdminUserDto>>>
    {
    }

    public class GetUsersQueryHandler : IRequestHandler<GetUsersQuery, BaseResponse<IReadOnlyList<AdminUserDto>>>
    {
        private readonly UserManager<ApplicationUser> _userManager;

        public GetUsersQueryHandler(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }

        public async Task<BaseResponse<IReadOnlyList<AdminUserDto>>> Handle(GetUsersQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var users = await _userManager.Users
                    .OrderBy(u => u.Email)
                    .ToListAsync(cancellationToken);

                var results = new List<AdminUserDto>(users.Count);

                foreach (var user in users)
                {
                    results.Add(new AdminUserDto
                    {
                        Id = user.Id,
                        FirstName = user.FirstName,
                        LastName = user.LastName,
                        Email = user.Email,
                        PhoneNumber = user.PhoneNumber,
                        EmailConfirmed = user.EmailConfirmed,
                        WalletCreated = user.WalletCreated ?? false,
                        Roles = await _userManager.GetRolesAsync(user),
                    });
                }

                return new BaseResponse<IReadOnlyList<AdminUserDto>>
                {
                    success = true,
                    message = "Users retrieved successfully.",
                    data = results
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error retrieving users for admin");

                return new BaseResponse<IReadOnlyList<AdminUserDto>>
                {
                    success = false,
                    message = "An error occurred while retrieving users."
                };
            }
        }
    }
}
