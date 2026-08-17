
namespace Domain.Dtos;
public class NombaTransferResponse
{
    public string code { get; set; }
    public string description { get; set; }
    public TransferData data { get; set; }
}

public class TransferData
{
    public string amount { get; set; }
    public Meta meta { get; set; }
    public int fee { get; set; }
    public DateTime timeCreated { get; set; }
    public string id { get; set; }
    public string type { get; set; }
    public string status { get; set; }
    public string source { get; set; }
    public string sourceUserId { get; set; }
    public string customerBillerId { get; set; }
    public string productId { get; set; }
}

public class Meta
{
    public string api_rrn { get; set; }
    public string narration { get; set; }
    public string recipientName { get; set; }
    public string sender_name { get; set; }
    public string merchantTxRef { get; set; }
    public string api_client_id { get; set; }
    public string currency { get; set; }
    public string hooksEligible { get; set; }
    public string banking_entity_id { get; set; }
    public string banking_entity_user_id { get; set; }
    public string banking_entity_type { get; set; }
    public string self_transaction { get; set; }
    public string transactionCategory { get; set; }
    public string accountNumber { get; set; }
    public string bankName { get; set; }
    public string bankCode { get; set; }
    public string sessionId { get; set; }
    public string user_referral_code { get; set; }
    public string amount_charged { get; set; }
    public string paymentVendor { get; set; }
    public string wallet_balance { get; set; }
    public string wallet_currency { get; set; }
    public string paymentVendorReference { get; set; }
    public string agent_commission { get; set; }
    public string useV2Fulfilment { get; set; }
}