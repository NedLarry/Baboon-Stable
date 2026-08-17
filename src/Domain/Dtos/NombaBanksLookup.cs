
namespace Domain.Dtos;
public class NombaBanksLookup
{
    public string code { get; set; }
    public string description { get; set; }
    public string message { get; set; }
    public bool status { get; set; }
    public List<BankInfo> data { get; set; }
}

public class BankInfo
{
    public string name { get; set; }
    public string code { get; set; }
    public object nipCode { get; set; }
    public string logo { get; set; }
}