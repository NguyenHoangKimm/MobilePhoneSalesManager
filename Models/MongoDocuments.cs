using MongoDB.Bson.Serialization.Attributes;

namespace QuanLyBanDienThoai.Models;

[BsonIgnoreExtraElements]
public sealed class ProductDocument
{
    [BsonId]
    public string MaSP { get; set; } = string.Empty;
    public string TenSP { get; set; } = string.Empty;
    public string MaHang { get; set; } = string.Empty;
    public string TenHang { get; set; } = string.Empty;
    public decimal GiaBan { get; set; }
    public int SoLuongTon { get; set; }
    public ThongSoKyThuatModel ThongSo { get; set; } = new();
    public string HinhAnh { get; set; } = string.Empty;
    public string MoTa { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class PhoneDetailDocument
{
    [BsonId]
    public string ProductId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string ModelSeries { get; set; } = string.Empty;
    public string ConditionType { get; set; } = "New";
    public string ConditionGrade { get; set; } = "100%";
    public string ConditionDescription { get; set; } = string.Empty;
    public int WarrantyMonths { get; set; } = 12;
    public string ColorName { get; set; } = string.Empty;
    public string ColorCode { get; set; } = "#111827";
    public string Image { get; set; } = string.Empty;
    public List<string> Gallery { get; set; } = [];
    public decimal OriginalPrice { get; set; }
    public decimal SellingPrice { get; set; }
    public int StockQuantity { get; set; }
    public string Sku { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }
    public string ScreenSize { get; set; } = string.Empty;
    public string Resolution { get; set; } = string.Empty;
    public string RAM { get; set; } = string.Empty;
    public string Storage { get; set; } = string.Empty;
    public string Battery { get; set; } = string.Empty;
    public string Camera { get; set; } = string.Empty;
    public string ChargingTechnology { get; set; } = string.Empty;
    public string Ports { get; set; } = string.Empty;
    public string Weight { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class ProductReviewDocument
{
    [BsonId]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProductId { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class InvoiceDocument
{
    [BsonId]
    public string MaHD { get; set; } = string.Empty;
    public string CheckoutToken { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "Unknown";
    public DateTime NgayLap { get; set; } = DateTime.Now;
    public KhachHangModel KhachHang { get; set; } = new();
    public string NhanVien { get; set; } = string.Empty;
    public List<ChiTietHoaDonModel> ChiTiet { get; set; } = [];
    public decimal TongTien { get; set; }
    public string GhiChu { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class AccountDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public string PasswordHash { get; set; } = string.Empty;
    public string SecurityStamp { get; set; } = string.Empty;
    public int Failures { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class BuyerOrderDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string CheckoutToken { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string Status { get; set; } = "Pending";
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string VoucherCode { get; set; } = string.Empty;
    public string VoucherTitle { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "COD";
    public string PaymentStatus { get; set; } = "Unpaid";
    public string? PaymentId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public List<BuyerOrderItem> Items { get; set; } = [];
    public List<OrderEvent> History { get; set; } = [];
}

[BsonIgnoreExtraElements]
public sealed class StockUnitDocument
{
    [BsonId]
    public string Code { get; set; } = string.Empty;
    public string AlternateCode { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Status { get; set; } = "Available";
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public string RegisteredBy { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public DateTimeOffset? SoldAt { get; set; }
    public decimal SalePrice { get; set; }
    public string Employee { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class VoucherDocument
{
    [BsonId]
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string DiscountType { get; set; } = "FixedAmount";
    public decimal DiscountValue { get; set; }
    public decimal MinOrderAmount { get; set; }
    public decimal? MaxDiscount { get; set; }
    public string StartDate { get; set; } = string.Empty;
    public string ExpiryDate { get; set; } = string.Empty;
    public string Status { get; set; } = "unused";
    public int UsageLimit { get; set; } = 100;
    public int PerAccountLimit { get; set; } = 1;
    public bool Public { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Benefits { get; set; } = string.Empty;
    public List<string> ProductIds { get; set; } = [];
}

[BsonIgnoreExtraElements]
public sealed class SupportConversationDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long AdminRead { get; set; }
    public long CustomerRead { get; set; }
    public long ContextVersion { get; set; }
    public SupportContext? Context { get; set; }
    public List<SupportMessageDocument> Messages { get; set; } = [];
}

[BsonIgnoreExtraElements]
public sealed class SupportMessageDocument
{
    public long Id { get; set; }
    public string Role { get; set; } = "User";
    public string Name { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public string Kind { get; set; } = "Text";
    public string Text { get; set; } = string.Empty;
    public SupportContext? Context { get; set; }
}

[BsonIgnoreExtraElements]
public sealed class AdvertisementDocument
{
    [BsonId]
    public string MaQC { get; set; } = string.Empty;
    public string TieuDe { get; set; } = string.Empty;
    public string MoTa { get; set; } = string.Empty;
    public string HinhAnh { get; set; } = string.Empty;
    public int ThuTu { get; set; } = 1;
    public int ThoiGianChuyenGiay { get; set; } = 6;
    public bool DangHienThi { get; set; } = true;
    public string PromotionCode { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class NewsDocument
{
    [BsonId]
    public string MaTT { get; set; } = string.Empty;
    public string TieuDe { get; set; } = string.Empty;
    public string TomTat { get; set; } = string.Empty;
    public string NoiDung { get; set; } = string.Empty;
    public string HinhAnh { get; set; } = string.Empty;
    public DateTime NgayDang { get; set; } = DateTime.Now;
    public string DanhMuc { get; set; } = "Tin công nghệ";
    public string TacGia { get; set; } = "Ban biên tập";
    public string LienKetGoc { get; set; } = string.Empty;
    public int LuotXem { get; set; }
    public bool NoiBat { get; set; }
}
