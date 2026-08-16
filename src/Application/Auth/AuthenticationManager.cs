using Application.EmailManagerr;
using Domain.Dtos;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Application.Auth
{
    public class AuthenticationManager
    {
        private const double DefaultTokenLifetimeMinutes = 60;

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;
        private ApplicationUser _user;
        private readonly ApplicationDbContext _context;
        private readonly EmailManager _emailManager;

        public AuthenticationManager(UserManager<ApplicationUser> userManager, IConfiguration configuration,
             ApplicationDbContext context, EmailManager emailManager)
        {
            _userManager = userManager;
            _configuration = configuration;
            _context = context;
            _emailManager = emailManager;
        }

        public async Task<bool> ValidateUser(string email, string password)
        {

            _user = await _userManager.FindByEmailAsync(email);
            return (_user != null && await _userManager.CheckPasswordAsync(_user, password));
        }

        public async Task<bool> UserEmailConfirmed()
        {
            return _user.EmailConfirmed;
        }

        public async Task<BaseResponse<LoginResponseDto>> SendEmailVerificationOtp()
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(_user);
            var emailVerificationToken = new Domain.Persistence.Entities.EmailVerification
            {
                Email = _user.Email,
                Token = token,
                CreatedAt = DateTime.UtcNow
            };

            await _context.EmailVerifications.AddAsync(emailVerificationToken);
            await _context.SaveChangesAsync();


            //TODO: Integrate email service to send the token to user's email
            await _emailManager.SendEmailVerificationToken(token, _user);

            return new BaseResponse<LoginResponseDto> { success = true, message = "email verification sent; Verify your email then you can login. "};
        }

        public async Task<LoginResponseDto> CreateToken(ApplicationUser _user)
        {
            var signingCredentials = GetSigningCredentials();

            var claims = await GetClaims(_user);

            var tokenOptions = GenerateTokenOptions(signingCredentials, claims);

            var token = new JwtSecurityTokenHandler().WriteToken(tokenOptions);

            var refreshToken = await GenerateSaveAndReturnRefreshToken(_user);

            return new LoginResponseDto { Token = token, RefreshToken = refreshToken };
        }
         
        public async Task<LoginResponseDto> CreateLoginToken()
        {
            var signingCredentials = GetSigningCredentials();

            var claims = await GetLoginClaims();

            var tokenOptions = GenerateTokenOptions(signingCredentials, claims);

            var token = new JwtSecurityTokenHandler().WriteToken(tokenOptions);

            var refreshToken = await GenerateSaveAndReturnRefreshToken(_user);

            return new LoginResponseDto { Token = token, RefreshToken = refreshToken };
        }

        public async Task<string> CreateRefreshToken()
        {
            var randomNumber = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);
            return Convert.ToBase64String(randomNumber);
        }

        public async Task<string> GenerateSaveAndReturnRefreshToken(ApplicationUser user)
        {
            var refreshToken = await CreateRefreshToken();

            user.RefreshToken = refreshToken;
            user.RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(4);

            await _userManager.UpdateAsync(user);

            return refreshToken;
        }


        public async Task<ApplicationUser?> ValidateRefreshToken(string userId, string refreshToken)
        {
            var user = await _userManager.FindByIdAsync(userId);

            if (user is null || !user.RefreshToken.Equals(refreshToken) || user.RefreshTokenExpiryTime <= DateTime.UtcNow)
            {
                return null;
            }

            return user;
        }  

        private SigningCredentials GetSigningCredentials()
        {
            var key =
           Encoding.UTF8.GetBytes(_configuration["JwtSettings:secretKey"]);
            var secret = new SymmetricSecurityKey(key);
            return new SigningCredentials(secret, SecurityAlgorithms.HmacSha256);
        }
        private async Task<List<Claim>> GetClaims(ApplicationUser _user)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, $"{_user.FirstName} {_user.LastName}"),
                new Claim(ClaimTypes.Email, _user.Email),
                new Claim(ClaimTypes.NameIdentifier, _user.Id)

            };

            await AddRoleClaims(claims, _user);

            return claims;
        }

        private async Task<List<Claim>> GetLoginClaims()
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, $"{_user.FirstName} {_user.LastName}"),
                new Claim(ClaimTypes.Email, _user.Email),
                new Claim(ClaimTypes.NameIdentifier, _user.Id)
            };

            await AddRoleClaims(claims, _user);

            return claims;
        }

        /// <summary>
        /// Without role claims on the token, [Authorize(Roles = ...)] can never match.
        /// </summary>
        private async Task AddRoleClaims(List<Claim> claims, ApplicationUser user)
        {
            var roles = await _userManager.GetRolesAsync(user);

            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        }
        private JwtSecurityToken GenerateTokenOptions(SigningCredentials signingCredentials, List<Claim> claims)
        {
            var jwtSettings = _configuration.GetSection("JwtSettings");

            // A missing or unparseable "expires" used to convert to 0 minutes, which issued
            // every token already expired - only the handler's default clock skew hid it.
            if (!double.TryParse(jwtSettings.GetSection("expires").Value, out var expiryMinutes) || expiryMinutes <= 0)
            {
                expiryMinutes = DefaultTokenLifetimeMinutes;
            }

            var tokenOptions = new JwtSecurityToken
            (
            issuer: jwtSettings.GetSection("validIssuer").Value,
            audience: jwtSettings.GetSection("validAudience").Value,
            claims: claims,
            // UtcNow, not Now: the exp claim is UTC, so local time skewed it by the machine's offset.
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: signingCredentials
            );
            return tokenOptions;
        }
    }
}
