using StrategicBaboon.Background.Jobs;
using Application;
using Application.Common.Behavior;
using Domain.Persistence;
using Domain.Persistence.Seed;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using StrategicBaboon.Extensions;
using System.Text;
using System.Text.Json.Serialization;

// Serilog is used through the static Log class across Application and Domain, so the
// static logger has to be assigned before anything else runs or those calls no-op.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("Logs/baboon-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);

// Route the framework's ILogger output through the same Serilog pipeline.
builder.Host.UseSerilog();

var jwtSettings = builder.Configuration.GetSection("JwtSettings");

// Add services to the container.
// Enums cross the wire by name rather than by ordinal, so a caller writes "Loanee" instead of
// 1 and responses read "Repaid" instead of 4. Integers are still accepted on the way in, so
// existing callers keep working.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.GetSection("secretKey").Value));

TokenValidationParameters BuildTokenValidationParameters(bool validateLifetime) => new()
{
    ValidateIssuer = true,
    ValidateAudience = true,
    ValidateLifetime = validateLifetime,
    ValidateIssuerSigningKey = true,
    ValidIssuer = jwtSettings.GetSection("validIssuer").Value,
    ValidAudience = jwtSettings.GetSection("validAudience").Value,
    IssuerSigningKey = signingKey
};

builder.Services.AddAuthentication(opt => {
    opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
{
    options.SaveToken = true;
    options.TokenValidationParameters = BuildTokenValidationParameters(validateLifetime: true);
})
// The refresh endpoint identifies the caller from their access token, which has necessarily
// expired by the time they need to refresh. This scheme still verifies the signature, issuer
// and audience - only the lifetime check is relaxed, and the refresh token itself is then
// validated against the database with its own expiry.
.AddJwtBearer(AuthSchemes.ExpiredToken, options =>
{
    options.SaveToken = true;
    options.TokenValidationParameters = BuildTokenValidationParameters(validateLifetime: false);
});
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "V1", Description = "V1", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Token must appear in header",
        Type = SecuritySchemeType.Http,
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
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new List<string>()
        }
    });

});

builder.Services.ConfigureIdentity();
builder.Services.ConfigureApplicationServices(builder.Configuration);
builder.Services.AddHttpContextAccessor();
// The local webhook simulator posts back to this instance through the real endpoint.
builder.Services.AddHttpClient();
builder.Services.ConfigureCors();
builder.Services.AddHostedService<CreateAccountAndWalletJob>();
builder.Services.AddHostedService<StrategicBaboon.Background.Jobs.SendEmailVerificationJob>();
builder.Services.AddHostedService<StrategicBaboon.Background.Jobs.LoanDueNotificationJob>();
builder.Services.AddHostedService<StrategicBaboon.Background.Jobs.OverdueLoanJob>();

// One bound copy of the loan schedule, so the jobs, the eligibility rules and the emails all
// quote the same penalty rate and accrual window.
builder.Services.Configure<Application.Common.Loans.LoanScheduleOptions>(
    builder.Configuration.GetSection(Application.Common.Loans.LoanScheduleOptions.SectionName));

// The verification and reset emails both state how long their link lasts. Binding the token
// lifespan to the same setting they read means the stated expiry cannot drift from the real one.
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    var hours = int.TryParse(builder.Configuration["App:TokenExpiryHours"], out var configured) && configured > 0
        ? configured
        : 24;

    options.TokenLifespan = TimeSpan.FromHours(hours);
});


builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    //options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), b => b.MigrationsAssembly("StrategicBaboon"));
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"), b => b.MigrationsAssembly("StrategicBaboon"));
});

builder.Services.AddMediatR(c =>
    c.RegisterServicesFromAssemblyContaining<ApplicationProgram>()
);

builder.Services.AddValidatorsFromAssembly(typeof(ApplicationProgram).Assembly);
// Order is execution order, outermost first:
//   Audit   - wraps everything, so refusals and thrown PIN failures are recorded too
//   Validation - rejects malformed input before any PIN attempt is counted against lockout
//   Pin     - innermost, so a verified PIN is the last thing before the handler touches money
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditBehavior<,>));
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TransactionPinBehavior<,>));

var app = builder.Build();

// Opt-in so a production start never rewrites its own schema or inserts dummy records.
if (app.Configuration.GetValue<bool>("Seeding:Enabled"))
{
    using var scope = app.Services.CreateScope();

    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
}

// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
//    app.UseSwagger();
//    app.UseSwaggerUI();
//}

// Configure the HTTP request pipeline.
app.UseMiddleware<ExceptionHandlerMiddleware>();

app.UseSwagger();

app.UseSwaggerUI();

app.UseRouting();

app.UseCors("CorsPolicy");

app.UseStaticFiles();

app.UseHttpsRedirection();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

try
{
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Top-level statements compile into an internal Program class, which
/// <c>WebApplicationFactory&lt;Program&gt;</c> cannot reach. Declaring the partial here makes it
/// public so the integration tests can boot this exact host rather than a rebuilt copy of it.
/// </summary>
public partial class Program { }

