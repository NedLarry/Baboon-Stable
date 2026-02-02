using Application;
using Application.Common.Behavior;
using Domain.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using StrategicBaboon.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.ConfigureCors();
builder.Services.ConfigureJWT(builder.Configuration);
builder.Services.ConfigureIdentity();
builder.Services.ConfigureApplicationServices();
builder.Services.ConfigureSwagger();
builder.Services.AddHttpContextAccessor();


builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), b => b.MigrationsAssembly("StrategicBaboon"));
});

builder.Services.AddMediatR(c =>
    c.RegisterServicesFromAssemblyContaining<ApplicationProgram>()
);

builder.Services.AddValidatorsFromAssembly(typeof(ApplicationProgram).Assembly);
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

var app = builder.Build();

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

app.UseAuthorization();

app.MapControllers();

app.Run();

