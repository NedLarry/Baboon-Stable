using Application.Common.Behavior;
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
                // Checked before the generic handlers: without it a refused PIN reads as a 500,
                // which tells the client the server broke rather than that the PIN was wrong.
                if (ex is TransactionPinException pinException)
                {
                    context.Response.StatusCode = (int)HttpStatusCode.Forbidden;

                    var responseObject = new BaseResponse<GlobalExceptionDto>
                    {
                        data = new GlobalExceptionDto
                        {
                            // The client switches on this to route to the PIN set-up screen
                            // rather than showing "wrong PIN" to someone who has never set one.
                            ResponseCode = pinException.Result.ToString(),
                            ResponseDescription = pinException.Message
                        },
                        message = pinException.Message,
                        success = false
                    };

                    var json = JsonSerializer.Serialize(responseObject);
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(json);

                    // Logged at warning, not error: a wrong PIN is a user event, not a fault.
                    Log.Warning("Transaction PIN refused: {Result}", pinException.Result);

                    return;
                }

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
            return string.Join("; ", ex.Errors.Select(e => e.ErrorMessage));
        }
    }
}
