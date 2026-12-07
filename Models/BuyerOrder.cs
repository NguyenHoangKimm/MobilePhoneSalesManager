namespace QuanLyBanDienThoai.Models;

public sealed class BuyerOrder
{
    public string Id { get; set; } = "";
    public string AccountId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string Status { get; set; } = "Pending";
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string Note { get; set; } = "";
    public string VoucherCode { get; set; } = "";
    public string VoucherTitle { get; set; } = "";
    public string PaymentMethod { get; set; } = "COD";
    public string PaymentStatus { get; set; } = "Unpaid";
    public string? PaymentId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public List<BuyerOrderItem> Items { get; set; } = [];
    public List<OrderEvent> History { get; set; } = [];
    public decimal Subtotal => Items.Sum(x => x.Subtotal);
    public decimal DiscountAmount => Items.Sum(x => x.DiscountAmount);
    public decimal Total => Items.Sum(x => x.Total);
    public string StatusLabel => StatusName(Status);
    public string PaymentMethodLabel => PaymentMethodName(PaymentMethod);
    public string PaymentStatusLabel => PaymentStatusName(PaymentStatus);
    public bool IsInProgress => Status is "Pending" or "Confirmed" or "Shipping";
    public static string PaymentMethodName(string method) => method switch
    {
        "COD" => "Thanh toán khi nhận hàng (COD)",
        "BankTransfer" => "Chuyển khoản ngân hàng (VietQR)",
        "MoMo" => "Ví điện tử MoMo",
        "VNPay" => "Cổng thanh toán VNPay",
        _ => method
    };
    public static string PaymentStatusName(string status) => status switch
    {
        "Unpaid" => "Chưa thanh toán",
        "Pending" => "Chờ thanh toán",
        "Paid" => "Đã thanh toán",
        "Failed" => "Thanh toán thất bại",
        "Cancelled" => "Đã hủy thanh toán",
        "Refunded" => "Đã hoàn tiền",
        _ => status
    };
    public static string StatusName(string status) => status switch
    {
        "Pending" => "Chờ xác nhận",
        "Confirmed" => "Đã xác nhận",
        "Shipping" => "Đang giao hàng",
        "Delivered" => "Đã giao hàng",
        "Cancelled" => "Đã hủy",
        _ => status
    };
    public static string[] NextStatuses(string status) => status switch
    {
        "Pending" => ["Confirmed", "Cancelled"],
        "Confirmed" => ["Shipping", "Cancelled"],
        "Shipping" => ["Delivered"],
        _ => []
    };
    public static string ActionName(string status) => status switch
    {
        "Confirmed" => "Xác nhận đơn hàng", "Shipping" => "Bắt đầu giao hàng", "Delivered" => "Xác nhận đã giao", "Cancelled" => "Hủy đơn hàng", _ => status
    };
}
public sealed class BuyerOrderItem
{
    public string ProductId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public string Options { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal Subtotal => UnitPrice * Quantity;
    public decimal Total => Subtotal - DiscountAmount;
}
public sealed record OrderEvent(string Status, DateTimeOffset At);
