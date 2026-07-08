using System;

namespace Domain.Dtos;

public class NombaVirtualAccountResponse
{
    public string code { get; set; }
    public string description { get; set; }
    public NombaVirtualAccountData data { get; set; }
}

public class NombaVirtualAccountData
{
    public DateTime createdAt { get; set; }
    public string accountHolderId { get; set; }
    public string accountRef { get; set; }
    public string bvn { get; set; }
    public string accountName { get; set; }
    public string currency { get; set; }
    public string bankName { get; set; }
    public string bankAccountNumber { get; set; }
    public string bankAccountName { get; set; }
    public string callbackUrl { get; set; }
    public bool expired { get; set; }
}