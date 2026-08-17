
namespace Domain.Dtos;
public class NombaBankNameLookupResponse
{
    public string code { get; set; }
    public string description { get; set; }
    public BankNameResponse data { get; set; }
}

public class BankNameResponse
{
    public string accountNumber { get; set; }
    public string accountName { get; set; }
}