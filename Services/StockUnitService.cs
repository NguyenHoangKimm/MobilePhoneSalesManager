using System.Text.RegularExpressions;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class StockUnitService(MongoDbContext db, DienThoaiXmlService phones)
{
    public List<StockUnit> GetAll() => db.StockUnits.Find(FilterDefinition<StockUnitDocument>.Empty)
        .ToList()
        .Select(Map)
        .OrderByDescending(x => x.RegisteredAt)
        .ToList();

    public StockUnit? Lookup(string code)
    {
        var normalized = Normalize(code);
        var doc = FindDocument(db, normalized);
        return doc == null ? null : Map(doc);
    }

    public void Register(RegisterStockUnitInput input, string employee)
    {
        lock (PrivateXmlStore.Gate)
        {
            var code = Normalize(input.Code);
            var alternate = string.IsNullOrWhiteSpace(input.AlternateCode) ? "" : Normalize(input.AlternateCode);
            if (code == alternate || FindDocument(db, code) != null || (alternate.Length > 0 && FindDocument(db, alternate) != null))
                throw new InvalidOperationException("IMEI/serial này đã được đăng ký. Mỗi máy và mã phụ chỉ được ghi nhận một lần.");

            var phone = phones.GetById(input.ProductId) ?? throw new InvalidOperationException("Phiên bản sản phẩm không còn tồn tại.");
            var registered = (int)db.StockUnits.CountDocuments(x => x.ProductId == phone.MaSP && x.Status == "Available");
            if (registered >= phone.SoLuongTon)
                throw new InvalidOperationException("Số máy đã gắn mã đạt số lượng tồn kho khả dụng. Hãy đối chiếu tồn kho trước khi đăng ký thêm.");

            db.StockUnits.InsertOne(new StockUnitDocument
            {
                Code = code,
                AlternateCode = alternate,
                ProductId = phone.MaSP,
                ProductName = phone.TenSP,
                Status = "Available",
                RegisteredAt = DateTimeOffset.UtcNow,
                RegisteredBy = employee
            });
        }
    }

    public static string Normalize(string code)
    {
        var value = (code ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(value, @"\A[A-Z0-9][A-Z0-9._/-]{2,79}\z"))
            throw new InvalidOperationException("Mã máy chưa hợp lệ. Quét IMEI/serial gồm 3–80 ký tự.");
        return value;
    }

    public void Unregister(string code)
    {
        lock (PrivateXmlStore.Gate)
        {
            var unit = FindDocument(db, Normalize(code)) ?? throw new InvalidOperationException("Mã máy không còn tồn tại.");
            if (unit.Status != "Available" || !string.IsNullOrEmpty(unit.Reference))
                throw new InvalidOperationException("Chỉ được gỡ mã chưa bán và chưa giữ cho đơn hàng.");
            db.StockUnits.DeleteOne(x => x.Code == unit.Code);
        }
    }

    public static StockUnitDocument? FindDocument(MongoDbContext db, string code)
    {
        return db.StockUnits.Find(x => x.Code == code || (x.AlternateCode != "" && x.AlternateCode == code)).FirstOrDefault();
    }

    public static void ReserveForOrder(MongoDbContext db, string productId, int quantity, string orderId)
    {
        var available = db.StockUnits.Find(x => x.ProductId == productId && x.Status == "Available").Limit(quantity).ToList();
        foreach (var unit in available)
        {
            var update = Builders<StockUnitDocument>.Update
                .Set(x => x.Status, "Reserved")
                .Set(x => x.Reference, orderId)
                .Set(x => x.Channel, "Online");
            db.StockUnits.UpdateOne(x => x.Code == unit.Code, update);
        }
    }

    public static void UpdateOrderUnits(MongoDbContext db, BuyerOrder order, string next)
    {
        var remainders = order.Items.ToDictionary(x => x.ProductId, x => x.Total - decimal.Floor(x.Total / x.Quantity) * x.Quantity, StringComparer.OrdinalIgnoreCase);
        var reserved = db.StockUnits.Find(x => x.Reference == order.Id && x.Status == "Reserved").ToList();
        foreach (var unit in reserved)
        {
            if (next == "Cancelled")
            {
                var update = Builders<StockUnitDocument>.Update
                    .Set(x => x.Status, "Available")
                    .Set(x => x.Reference, "")
                    .Set(x => x.Channel, "");
                db.StockUnits.UpdateOne(x => x.Code == unit.Code, update);
            }
            else if (next == "Delivered")
            {
                var item = order.Items.First(x => string.Equals(x.ProductId, unit.ProductId, StringComparison.OrdinalIgnoreCase));
                var extra = Math.Min(1, remainders[item.ProductId]);
                remainders[item.ProductId] -= extra;
                MarkSold(db, unit.Code, order.Id, "Online", decimal.Floor(item.Total / item.Quantity) + extra, "Đơn trực tuyến");
            }
        }
    }

    public static void MarkSold(MongoDbContext db, string code, string reference, string channel, decimal price, string employee)
    {
        var update = Builders<StockUnitDocument>.Update
            .Set(x => x.Status, "Sold")
            .Set(x => x.Reference, reference)
            .Set(x => x.Channel, channel)
            .Set(x => x.SoldAt, DateTimeOffset.UtcNow)
            .Set(x => x.SalePrice, price)
            .Set(x => x.Employee, employee);
        db.StockUnits.UpdateOne(x => x.Code == code, update);
    }

    private static StockUnit Map(StockUnitDocument unit) => new(
        unit.Code, unit.AlternateCode, unit.ProductId, unit.ProductName, unit.Status,
        unit.RegisteredAt, unit.Reference, unit.Channel, unit.SoldAt, unit.SalePrice, unit.Employee);
}
