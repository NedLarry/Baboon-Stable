using System.ComponentModel.DataAnnotations.Schema;
namespace Domain.Persistence.Entities;
public class WalletAccount : Base.Base
{
    [InverseProperty(nameof(Wallet.WalletAccount))]
    public Wallet Wallet { get; set; }

    public DateTime createdAt { get; set; }
    public string? accountHolderId { get; set; }
    public string? accountRef { get; set; }
    public string? bvn { get; set; }
    public string? accountName { get; set; }
    public string? currency { get; set; }
    public string? bankName { get; set; }
    public string? bankAccountNumber { get; set; }
    public string? bankAccountName { get; set; }
    public string? callbackUrl { get; set; }

    public string UserId { get; set; }

    [ForeignKey("UserId")]
    public ApplicationUser User { get; set; }
}