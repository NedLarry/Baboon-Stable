using Domain.Persistence.Entities;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.EmailManagerr
{
    public class EmailManager
    {
        private readonly IConfiguration _configuration;
        private readonly MimeMessage _mimeMessage;
        public EmailManager(IConfiguration configuration)
        {
            _configuration = configuration;
            _mimeMessage = new MimeMessage();
        }


        public async Task SendEmailVerificationToken(string token, ApplicationUser _user)
        {
            try
            {
                //TODO: prepare connection
                var from = new MailboxAddress(_configuration["EmailConnection:FromName"], _configuration["EmailConnection:FromEmail"]);
                var to = new MailboxAddress($"{_user.FirstName} {_user.LastName}", _user.Email);

                _mimeMessage.Subject = "Email Verification Token";
                _mimeMessage.From.Add(from);
                _mimeMessage.To.Add(to);

                _mimeMessage.Body = new TextPart("plain")
                {
                    Text = $"Dear {_user.FirstName},\n\nPlease use the following token to verify your email address: {token}\n\n"
                };

                using var smtpClient = new MailKit.Net.Smtp.SmtpClient();

                await smtpClient.ConnectAsync(_configuration["EmailConnection:Host"], int.Parse(_configuration["EmailConnection:Port"]));
                await smtpClient.SendAsync(_mimeMessage);

                await smtpClient.DisconnectAsync(true);

                Log.Information("Email verification token sent successfully to user with email: {@email}", _user.Email);

            }
            catch (Exception)
            {
                Log.Error("An error occurred while sending email verification token to user with email: {@email}", _user.Email);
                throw;
            }

        }

        public async Task SendPasswordResetToken(string token, ApplicationUser _user)
        {
            try
            {
                //TODO: prepare connection
                var from = new MailboxAddress(_configuration["EmailConnection:FromName"], _configuration["EmailConnection:FromEmail"]);
                var to = new MailboxAddress($"{_user.FirstName} {_user.LastName}", _user.Email);

                _mimeMessage.Subject = "Email Verification Token";
                _mimeMessage.From.Add(from);
                _mimeMessage.To.Add(to);

                _mimeMessage.Body = new TextPart("plain")
                {
                    Text = $"Dear {_user.FirstName},\n\nPlease use the following token to reset your password: {token}\n\n"
                };

                using var smtpClient = new MailKit.Net.Smtp.SmtpClient();

                await smtpClient.ConnectAsync(_configuration["EmailConnection:Host"], int.Parse(_configuration["EmailConnection:Port"]));
                await smtpClient.SendAsync(_mimeMessage);

                await smtpClient.DisconnectAsync(true);

                Log.Information("Email verification token sent successfully to user with email: {@email}", _user.Email);

            }
            catch (Exception)
            {
                Log.Error("An error occurred while sending email verification token to user with email: {@email}", _user.Email);
                throw;
            }

        }

        public async Task SendPasswordResetSuccessEmail(ApplicationUser _user)
        {
            try
            {
                //TODO: prepare connection
                var from = new MailboxAddress(_configuration["EmailConnection:FromName"], _configuration["EmailConnection:FromEmail"]);
                var to = new MailboxAddress($"{_user.FirstName} {_user.LastName}", _user.Email);

                _mimeMessage.Subject = "Email Verification Token";
                _mimeMessage.From.Add(from);
                _mimeMessage.To.Add(to);

                _mimeMessage.Body = new TextPart("plain")
                {
                    Text = $"Dear {_user.FirstName}, your password has been successfully reset"
                };

                using var smtpClient = new MailKit.Net.Smtp.SmtpClient();

                await smtpClient.ConnectAsync(_configuration["EmailConnection:Host"], int.Parse(_configuration["EmailConnection:Port"]));
                await smtpClient.SendAsync(_mimeMessage);

                await smtpClient.DisconnectAsync(true);

                Log.Information("Email successfully to user with email: {@email}", _user.Email);

            }
            catch (Exception)
            {
                Log.Error("An error occurred while sending email verification token to user with email: {@email}", _user.Email);
                throw;
            }

        }
    }
}