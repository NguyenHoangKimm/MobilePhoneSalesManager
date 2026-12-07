using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class CustomerOrderService(
    MongoDbContext db,
    DienThoaiXmlService phones,
    PhoneDetailXmlService details,
    SupportChatService chat,
    VoucherService vouchers)
{
    public List<BuyerOrder> GetAll(string? accountId = null)
    {
        var filter = accountId == null
            ? FilterDefinition<BuyerOrderDocument>.Empty
            : Builders<BuyerOrderDocument>.Filter.Eq(x => x.AccountId, accountId);
        return db.BuyerOrders.Find(filter)
            .ToList()
            .Select(Map)
            .OrderByDescending(x => x.CreatedAt)
            .ToList();
    }

    public BuyerOrder? Get(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var doc = db.BuyerOrders.Find(x => x.Id == id).FirstOrDefault();
        return doc == null ? null : Map(doc);
    }

    public HashSet<string> PurchasedProductIds(string accountId) => GetAll(accountId)
        .Where(x => x.Status == "Delivered")
        .SelectMany(x => x.Items)
        .Where(x => x.Quantity > 0)
        .Select(x => x.ProductId)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public BuyerOrder? DeliveredPurchase(string accountId, string productId) => GetAll(accountId)
        .FirstOrDefault(x => x.Status == "Delivered" && x.Items.Any(i => i.Quantity > 0 && string.Equals(i.ProductId, productId, StringComparison.OrdinalIgnoreCase)));

    public BuyerOrder Create(string accountId, CustomerOrderRequestModel input)
    {
        if (!Guid.TryParse(input.CheckoutToken, out _) || input.Items.Count is < 1 or > 20 || input.Items.Any(x => x.Quantity is < 1 or > 20))
            throw new InvalidOperationException("Giỏ hàng chưa hợp lệ. Mỗi đơn có tối đa 20 mẫu, mỗi mẫu tối đa 20 máy.");

        var method = string.IsNullOrWhiteSpace(input.PaymentMethod) ? "COD" : input.PaymentMethod.Trim();
        if (method is not ("COD" or "BankTransfer" or "MoMo" or "VNPay"))
            throw new InvalidOperationException("Phương thức thanh toán không hợp lệ.");

        lock (PrivateXmlStore.Gate)
        {
            var existing = db.BuyerOrders.Find(x => x.AccountId == accountId && x.CheckoutToken == input.CheckoutToken).FirstOrDefault();
            if (existing != null) return Map(existing);

            var quote = Quote(accountId, input.Items, input.VoucherCode);
            var now = DateTimeOffset.UtcNow;
            var doc = new BuyerOrderDocument
            {
                Id = $"DH-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}",
                AccountId = accountId,
                CheckoutToken = input.CheckoutToken,
                CreatedAt = now,
                Status = "Pending",
                CustomerName = input.CustomerName.Trim(),
                Phone = input.Phone,
                Address = input.Address.Trim(),
                Note = input.Note?.Trim() ?? "",
                VoucherCode = quote.VoucherCode,
                VoucherTitle = quote.VoucherTitle,
                PaymentMethod = method,
                PaymentStatus = method == "COD" ? "Unpaid" : "Pending",
                Items = quote.Lines,
                History = [new OrderEvent("Pending", now)]
            };

            db.BuyerOrders.InsertOne(doc);
            chat.NotifyChanged(accountId);
            return Map(doc);
        }
    }

    public CheckoutQuote Quote(string accountId, List<CustomerOrderRequestItem> requested, string? voucherCode)
    {
        if (requested.Count is < 1 or > 20 || requested.Any(x => x.Quantity is < 1 or > 20))
            throw new InvalidOperationException("Mỗi đơn có từ 1 đến 20 phiên bản, mỗi phiên bản tối đa 20 máy.");

        lock (PrivateXmlStore.Gate)
        {
            var products = phones.GetAll().ToDictionary(x => x.MaSP, StringComparer.OrdinalIgnoreCase);
            var lines = requested.GroupBy(x => x.ProductId, StringComparer.OrdinalIgnoreCase).Select(group =>
            {
                var quantity = group.Sum(x => x.Quantity);
                if (!products.TryGetValue(group.Key ?? "", out var phone) || quantity > Math.Min(20, phone.SoLuongTon))
                    throw new InvalidOperationException("Một sản phẩm đã hết hàng hoặc không đủ số lượng. Hãy cập nhật lại giỏ hàng.");
                var meta = details.GetProductMetadata(phone.MaSP);
                return new BuyerOrderItem
                {
                    ProductId = phone.MaSP,
                    Name = phone.TenSP,
                    Image = phone.HinhAnh,
                    UnitPrice = phone.GiaBan,
                    Quantity = quantity,
                    Options = $"{meta?.ColorName} · {phone.ThongSo.BoNhoTrong} · Bảo hành {meta?.WarrantyMonths ?? 0} tháng"
                };
            }).ToList();
            return vouchers.Apply(accountId, voucherCode, lines);
        }
    }

    public void ChangeStatus(string id, string next, string? ownerId = null)
    {
        var accountId = "";
        lock (PrivateXmlStore.Gate)
        {
            var doc = db.BuyerOrders.Find(x => x.Id == id).FirstOrDefault();
            if (doc == null || (ownerId != null && doc.AccountId != ownerId))
                throw new InvalidOperationException("Không tìm thấy đơn hàng.");

            var order = Map(doc);
            accountId = order.AccountId;
            if (ownerId != null && (order.Status != "Pending" || next != "Cancelled"))
                throw new InvalidOperationException("Chỉ có thể hủy đơn đang chờ xác nhận. Hãy nhắn hỗ trợ nếu cần thay đổi đơn đã xác nhận.");
            if (!BuyerOrder.NextStatuses(order.Status).Contains(next))
                throw new InvalidOperationException("Trạng thái đơn hàng đã thay đổi. Vui lòng tải lại để xem thông tin mới.");

            if (next == "Confirmed" || (order.Status == "Confirmed" && next == "Cancelled"))
            {
                foreach (var item in order.Items)
                {
                    var product = db.Products.Find(x => x.MaSP == item.ProductId).FirstOrDefault();
                    if (product == null) throw new InvalidOperationException("Sản phẩm trong đơn không còn tồn tại.");
                    var remaining = checked(product.SoLuongTon - (next == "Confirmed" ? item.Quantity : -item.Quantity));
                    if (remaining < 0) throw new InvalidOperationException("Kho không đủ hàng để xác nhận đơn. Hãy kiểm tra lại tồn kho.");
                    db.Products.UpdateOne(x => x.MaSP == product.MaSP, Builders<ProductDocument>.Update.Set(x => x.SoLuongTon, remaining));
                    if (next == "Confirmed") StockUnitService.ReserveForOrder(db, item.ProductId, item.Quantity, order.Id);
                }
            }

            StockUnitService.UpdateOrderUnits(db, order, next);

            var update = Builders<BuyerOrderDocument>.Update
                .Set(x => x.Status, next)
                .Push(x => x.History, new OrderEvent(next, DateTimeOffset.UtcNow));

            // Nếu giao hàng thành công với COD thì ghi nhận đã thanh toán
            if (next == "Delivered" && doc.PaymentMethod == "COD" && doc.PaymentStatus != "Paid")
            {
                update = update
                    .Set(x => x.PaymentStatus, "Paid")
                    .Set(x => x.PaidAt, DateTimeOffset.UtcNow);
            }

            db.BuyerOrders.UpdateOne(x => x.Id == doc.Id, update);
        }
        chat.NotifyChanged(accountId);
    }

    public static BuyerOrder Map(BuyerOrderDocument doc) => new()
    {
        Id = doc.Id,
        AccountId = doc.AccountId,
        CreatedAt = doc.CreatedAt,
        Status = doc.Status,
        CustomerName = doc.CustomerName,
        Phone = doc.Phone,
        Address = doc.Address,
        Note = doc.Note,
        VoucherCode = doc.VoucherCode,
        VoucherTitle = doc.VoucherTitle,
        PaymentMethod = string.IsNullOrWhiteSpace(doc.PaymentMethod) ? "COD" : doc.PaymentMethod,
        PaymentStatus = string.IsNullOrWhiteSpace(doc.PaymentStatus) ? "Unpaid" : doc.PaymentStatus,
        PaymentId = doc.PaymentId,
        PaidAt = doc.PaidAt,
        Items = doc.Items ?? [],
        History = doc.History ?? []
    };
}
