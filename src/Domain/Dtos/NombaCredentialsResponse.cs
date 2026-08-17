
namespace Domain.Dtos;
public class NombaCredentialsResponse
{
    public string code { get; set; }
    public string description { get; set; }
    public NombaCredentialsData data { get; set; }
}

public class NombaCredentialsData
{
    public string businessId { get; set; }
    public string access_token { get; set; }
    public string refresh_token { get; set; }
    public DateTime expiresAt { get; set; }
}