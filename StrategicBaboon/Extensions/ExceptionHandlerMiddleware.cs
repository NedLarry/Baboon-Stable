using Domain.Dtos;
using FluentValidation;
using Serilog;
using System.Net;
using System.Text.Json;

namespace StrategicBaboon.Extensions
{
    public class ExceptionHandlerMiddleware
    {
        private readonly RequestDelegate _next;

        public ExceptionHandlerMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                if (ex is InvalidOperationException invalidOperationException)
                {
                    context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                    var responseObject = new BaseResponse<GlobalExceptionDto>
                    {
                        data = new GlobalExceptionDto
                        {
                            ResponseCode = "403",
                            ResponseDescription = invalidOperationException.Message
                        },
                        message = invalidOperationException.Message,
                        success = false
                    };
                    var json = JsonSerializer.Serialize(responseObject);
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(json);
                }
                else if (ex is ValidationException validationException)
                {
                    context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
                    var responseObject = new BaseResponse<GlobalExceptionDto>
                    {
                        data = new GlobalExceptionDto
                        {
                            ResponseCode = "400",
                            ResponseDescription = GetValidationErrors(validationException)
                        },
                        message = ex.Message,
                        success = false
                    };

                    var json = JsonSerializer.Serialize(responseObject);
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(json);
                }
                else
                {

                    context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

                    var responseObject = new BaseResponse<GlobalExceptionDto>
                    {

                        data = new GlobalExceptionDto
                        {
                            ResponseCode = HttpStatusCode.InternalServerError.ToString(),
                            ResponseDescription = ex.Message
                        },
                        message = "an error while processing",
                        success = false
                    };

                    var json = JsonSerializer.Serialize(responseObject);

                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(json);
                }
                Log.Error(ex, "An unhandled exception occurred.");

            }
        }

        private string GetValidationErrors(ValidationException ex)
        {
            return string.Join(",", ex.Errors.SelectMany(e => e.ErrorMessage));
        }
    }
}
