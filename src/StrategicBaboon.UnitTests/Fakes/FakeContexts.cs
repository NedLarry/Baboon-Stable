using Application.Services.interfaces;

namespace StrategicBaboon.UnitTests.Fakes;

public class FakeUserContext : IUserContext
{
    public string UserId { get; set; } = "user-1";

    public string Email { get; set; } = "chidi@baboon.test";

    public string Name { get; set; } = "Chidi Okeke";

    public string BearerToken { get; set; } = "token";

    public string ActorIp() => "127.0.0.1";
}

public class FakeRequestContext : IRequestContext
{
    public string? IpAddress { get; set; } = "102.89.1.7";

    public string? UserAgent { get; set; } = "Mozilla/5.0 (test)";

    public string? HttpMethod { get; set; } = "POST";

    public string? Path { get; set; } = "/api/Loan/42/repay";

    public string? Roles { get; set; } = "Loanee";

    public string? CorrelationId { get; set; } = "trace-abc";
}
