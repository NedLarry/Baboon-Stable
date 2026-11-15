using Application.Auth;
using StrategicBaboon.Background.Services;
using Application.Common.Helpers;
using Application.Emails;
using Application.Services;
using Application.Services.interfaces;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Persistence.Seed;
using Domain.Repositories;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Reflection;
using System.Text;

namespace StrategicBaboon.Extensions
{
    public static class ConfigureServices
    {
        public static void ConfigureCors(this IServiceCollection services) =>
    services.AddCors(options =>
    {
        options.AddPolicy("CorsPolicy", builder =>
        builder.AllowAnyOrigin()
        .AllowAnyMethod()
        .AllowAnyHeader());
    });

        public static void ConfigureIdentity(this IServiceCollection services)
        {

            var builder = services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredLength = 10;
                o.User.RequireUniqueEmail = true;
            });
            builder = new IdentityBuilder(builder.UserType, typeof(IdentityRole), builder.Services);
            builder.AddEntityFrameworkStores<ApplicationDbContext>()
            // Registers RoleManager, without which roles can be stored but never managed.
            .AddRoles<IdentityRole>()
            .AddDefaultTokenProviders();
        }

        public static void ConfigureApplicationServices(this IServiceCollection services, IConfiguration configuration)
        {
            // Configure Redis caching
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = configuration.GetConnectionString("Redis") ?? "localhost:6379";
            });
            
            services.AddTransient<UserManager<ApplicationUser>>();
            services.AddTransient<AuthenticationManager>();
            services.AddTransient<IEmailManager, EmailManager>();

            // Two swappable seams so the whole platform runs locally with no SMTP server, no
            // Nomba credentials and no network. Both default to the mock: a fresh clone should
            // work before anyone has been handed a secret. Flip the Mode to go live - nothing
            // else changes, because composition and business logic sit above the seam.
            var emailMode = configuration["EmailConnection:Mode"] ?? "Local";
            var nombaMode = configuration["NombaConnection:Mode"] ?? "Mock";

            if (emailMode.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
            {
                services.AddTransient<IEmailDispatcher, SmtpEmailDispatcher>();
            }
            else
            {
                services.AddTransient<IEmailDispatcher, FileEmailDispatcher>();
            }

            // PaymentProvider picks the payment gateway: Mock, Nomba or Instantly. Unset, it
            // follows the older NombaConnection:Mode (Live = Nomba), so existing configuration
            // keeps working.
            var paymentProvider = configuration["PaymentProvider"]
                ?? (nombaMode.Equals("Live", StringComparison.OrdinalIgnoreCase) ? "Nomba" : "Mock");

            if (paymentProvider.Equals("Instantly", StringComparison.OrdinalIgnoreCase))
            {
                var instantly = configuration.GetSection(InstantlyOptions.SectionName).Get<InstantlyOptions>() ?? new InstantlyOptions();

                // Checked now, so a deployment missing its keys fails at startup rather than on
                // the first customer's withdrawal.
                instantly.Validate();

                services.AddHttpClient<INombaApiService, InstantlyApiService>(client =>
                {
                    client.BaseAddress = new Uri(instantly.BaseUrl);
                    client.Timeout = TimeSpan.FromSeconds(instantly.TimeoutSeconds);
                    client.DefaultRequestHeaders.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", instantly.SecretKey);
                });
            }
            else if (paymentProvider.Equals("Nomba", StringComparison.OrdinalIgnoreCase))
            {
                services.AddScoped<INombaApiService, NombaApiService>();
            }
            else if (paymentProvider.Equals("Mock", StringComparison.OrdinalIgnoreCase))
            {
                services.AddScoped<INombaApiService, MockNombaApiService>();
            }
            else
            {
                throw new InvalidOperationException($"Unknown PaymentProvider '{paymentProvider}'. Use Mock, Nomba or Instantly.");
            }

            Log.Information("Email dispatch: {EmailMode}. Payment provider: {PaymentProvider}.", emailMode, paymentProvider);
            services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblies(Assembly.GetExecutingAssembly()));
            services.AddTransient<ILoanRequestRepository, LoanRequestRepository>();
            services.AddTransient<IEmailVerificationRepository, EmailVerificationRepository>();
            services.AddScoped<IUserContext, UserContext>();
            services.AddTransient<IUnitOfworkRepository, UnitOfWorkRepository>();
            services.AddScoped<IJobService, JobService>();
            // Administrators are configuration, not registration. Bound once here so the seeder
            // stays free of a configuration dependency.
            var admins = configuration.GetSection("Seeding:Admins").Get<List<AdminSeedAccount>>()
                         ?? new List<AdminSeedAccount>();

            services.AddSingleton<IEnumerable<AdminSeedAccount>>(admins);
            services.AddScoped<DatabaseSeeder>();
            services.AddScoped<IWalletLedgerService, WalletLedgerService>();
            services.AddScoped<ILoanFundingService, LoanFundingService>();
            services.AddScoped<ILoanEligibilityService, LoanEligibilityService>();
            services.AddScoped<IEmailVerificationService, EmailVerificationService>();
            services.AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
            services.AddScoped<ITransactionPinService, TransactionPinService>();
            services.AddScoped<IAuditTrailService, AuditTrailService>();
            services.AddScoped<IRequestContext, RequestContext>();
            services.AddSingleton<IWebhookSignatureVerifier, WebhookSignatureVerifier>();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IInstantlyWebhookVerifier, InstantlyWebhookVerifier>();
        }

        public static void ConfigureSwagger(this IServiceCollection services)
        {
            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new OpenApiInfo { Title = "V1", Description = "strategic baboon V1", Version = "v1" });
                c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Description = "Token must appear in header",
                    Type = SecuritySchemeType.ApiKey,
                    Name = "Authorization",
                    In = ParameterLocation.Header,
                    Scheme = "Bearer"
                });
                c.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    {
                        new OpenApiSecurityScheme
                        {
                            Name = "Authorization",
                            Type = SecuritySchemeType.ApiKey,
                            In = ParameterLocation.Header,
                            Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer Token" }
                        },
                        new List<string>()
                    }
                });

            });
        }

        public static void ConfigureJWT(this IServiceCollection services, IConfiguration configuration)
        {
            var jwtSettings = configuration.GetSection("JwtSettings");
            services.AddAuthentication(opt => {
                opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSettings.GetSection("validIssuer").Value,
                    ValidAudience = jwtSettings.GetSection("validAudience").Value,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.GetSection("secretKey").Value))
                };
            });
        }
    }
}
