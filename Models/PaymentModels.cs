using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace QuanLyBanDienThoai.Models;

[BsonIgnoreExtraElements]
public sealed class PaymentTransaction
{
    [BsonId]
    public string Id { get; set; } = string.Empty;
    public string PaymentCode { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Method { get; set; } = "BankTransfer"; // COD | BankTransfer | MoMo | VNPay
    public string Status { get; set; } = "Pending";      // Pending | Paid | Failed | Cancelled | Refunded
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "VND";
    public string Provider { get; set; } = "Manual";
    public string? TransactionRef { get; set; }
    public string? QrContent { get; set; }
    public string? PaymentUrl { get; set; }
    public string? BankCode { get; set; }
    public string? BankAccount { get; set; }
    public string? BankAccountName { get; set; }
    public string? TransferContent { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddMinutes(30);
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    public List<PaymentEvent> History { get; set; } = [];
}

public sealed record PaymentEvent(string Status, string Message, DateTimeOffset At, string? Actor = null);

public sealed class CreatePaymentRequest
{
    [Required(ErrorMessage = "Vui lòng cung cấp mã đơn hàng (orderId).")]
    public string OrderId { get; set; } = string.Empty;

    [RegularExpression("COD|BankTransfer|MoMo|VNPay", ErrorMessage = "Method phải là COD, BankTransfer, MoMo hoặc VNPay.")]
    public string Method { get; set; } = "BankTransfer";

    [StringLength(500)]
    public string? Note { get; set; }
}

public sealed class ConfirmPaymentRequest
{
    [StringLength(120)]
    public string? TransactionRef { get; set; }

    [StringLength(80)]
    public string? Provider { get; set; }

    public decimal? PaidAmount { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    [StringLength(100)]
    public string? ConfirmedBy { get; set; }
}

public sealed class PaymentWebhookRequest
{
    public string? PaymentCode { get; set; }
    public string? OrderId { get; set; }
    public string? TransactionRef { get; set; }
    public string? Provider { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Paid"; // Paid | Failed
    public string? Note { get; set; }
}

public sealed class CancelPaymentRequest
{
    [StringLength(500)]
    public string? Reason { get; set; }
}

public sealed class RefundPaymentRequest
{
    [StringLength(500)]
    public string? Reason { get; set; }

    [StringLength(100)]
    public string? RefundedBy { get; set; }
}
