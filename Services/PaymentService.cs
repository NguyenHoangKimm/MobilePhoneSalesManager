using System.Web;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class PaymentService
{
    private readonly MongoDbContext _db;
    private readonly SupportChatService _chat;
    private readonly PaymentSettings _settings;

    public PaymentService(MongoDbContext db, SupportChatService chat, IConfiguration configuration)
    {
        _db = db;
        _chat = chat;
        _settings = configuration.GetSection("PaymentSettings").Get<PaymentSettings>() ?? new PaymentSettings();
    }

    public string WebhookSecret => _settings.WebhookSecret;

    public List<PaymentTransaction> GetAll(string? status = null, string? method = null, string? orderId = null)
    {
        var filters = new List<FilterDefinition<PaymentTransaction>>();
        if (!string.IsNullOrWhiteSpace(status))
            filters.Add(Builders<PaymentTransaction>.Filter.Eq(x => x.Status, status.Trim()));
        if (!string.IsNullOrWhiteSpace(method))
            filters.Add(Builders<PaymentTransaction>.Filter.Eq(x => x.Method, method.Trim()));
        if (!string.IsNullOrWhiteSpace(orderId))
            filters.Add(Builders<PaymentTransaction>.Filter.Eq(x => x.OrderId, orderId.Trim()));

        var filter = filters.Count > 0 ? Builders<PaymentTransaction>.Filter.And(filters) : FilterDefinition<PaymentTransaction>.Empty;
        return _db.Payments.Find(filter).ToList().OrderByDescending(x => x.CreatedAt).ToList();
    }

    public PaymentTransaction? GetByIdOrCode(string idOrCode)
    {
        if (string.IsNullOrWhiteSpace(idOrCode)) return null;
        var key = idOrCode.Trim();
        return _db.Payments.Find(x => x.Id == key || x.PaymentCode == key).FirstOrDefault();
    }

    public List<PaymentTransaction> GetByOrderId(string orderId)
    {
        if (string.IsNullOrWhiteSpace(orderId)) return [];
        return _db.Payments.Find(x => x.OrderId == orderId.Trim())
            .ToList()
            .OrderByDescending(x => x.CreatedAt)
            .ToList();
    }

    public PaymentTransaction? GetLatestForOrder(string orderId) => GetByOrderId(orderId).FirstOrDefault();

    public PaymentTransaction CreatePayment(CreatePaymentRequest request, string? baseUrl = null)
    {
        if (string.IsNullOrWhiteSpace(request.OrderId))
            throw new InvalidOperationException("Mã đơn hàng (orderId) không được để trống.");

        var method = string.IsNullOrWhiteSpace(request.Method) ? "BankTransfer" : request.Method.Trim();
        if (method is not ("COD" or "BankTransfer" or "MoMo" or "VNPay"))
            throw new InvalidOperationException("Phương thức thanh toán không hợp lệ. Hỗ trợ: COD, BankTransfer, MoMo, VNPay.");

        lock (PrivateXmlStore.Gate)
        {
            var orderDoc = _db.BuyerOrders.Find(x => x.Id == request.OrderId.Trim()).FirstOrDefault()
                ?? throw new InvalidOperationException($"Không tìm thấy đơn hàng '{request.OrderId}'.");

            if (orderDoc.Status == "Cancelled")
                throw new InvalidOperationException("Đơn hàng đã bị hủy, không thể tạo giao dịch thanh toán.");
            if (orderDoc.PaymentStatus == "Paid")
                throw new InvalidOperationException("Đơn hàng này đã được thanh toán hoàn tất.");

            var existingPending = _db.Payments.Find(x => x.OrderId == orderDoc.Id && x.Status == "Pending" && x.Method == method).FirstOrDefault();
            if (existingPending != null) return existingPending;

            var order = CustomerOrderService.Map(orderDoc);
            var now = DateTimeOffset.UtcNow;
            var paymentId = $"PAY-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
            var paymentCode = $"TT{now:yyyyMMdd}{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            var transferContent = $"{paymentCode} {order.Id}";
            var provider = method switch
            {
                "BankTransfer" => "VietQR",
                "MoMo" => "MoMo",
                "VNPay" => "VNPay",
                _ => "COD"
            };

            string? qrContent = null;
            string? paymentUrl = null;
            if (method == "BankTransfer")
            {
                var amountInt = (long)Math.Round(order.Total);
                qrContent = $"https://img.vietqr.io/image/{Uri.EscapeDataString(_settings.BankCode)}-{Uri.EscapeDataString(_settings.BankAccount)}-compact2.png?amount={amountInt}&addInfo={Uri.EscapeDataString(transferContent)}&accountName={Uri.EscapeDataString(_settings.BankAccountName)}";
                paymentUrl = qrContent;
            }
            else if (method is "MoMo" or "VNPay")
            {
                var origin = string.IsNullOrWhiteSpace(baseUrl) ? "http://localhost:5193" : baseUrl.TrimEnd('/');
                paymentUrl = $"{origin}/Orders/Details/{Uri.EscapeDataString(order.Id)}?paymentId={Uri.EscapeDataString(paymentId)}";
                qrContent = $"{provider}://pay?code={HttpUtility.UrlEncode(paymentCode)}&amount={(long)Math.Round(order.Total)}";
            }

            var payment = new PaymentTransaction
            {
                Id = paymentId,
                PaymentCode = paymentCode,
                OrderId = order.Id,
                AccountId = order.AccountId,
                CustomerName = order.CustomerName,
                Phone = order.Phone,
                Method = method,
                Status = "Pending",
                Amount = order.Total,
                Currency = "VND",
                Provider = provider,
                QrContent = qrContent,
                PaymentUrl = paymentUrl,
                BankCode = method == "BankTransfer" ? _settings.BankCode : null,
                BankAccount = method == "BankTransfer" ? _settings.BankAccount : null,
                BankAccountName = method == "BankTransfer" ? _settings.BankAccountName : null,
                TransferContent = transferContent,
                Note = request.Note?.Trim(),
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(Math.Max(5, _settings.ExpiryMinutes)),
                History = [new PaymentEvent("Pending", $"Khởi tạo giao dịch thanh toán qua {BuyerOrder.PaymentMethodName(method)}.", now, "System")]
            };

            _db.Payments.InsertOne(payment);

            var orderUpdate = Builders<BuyerOrderDocument>.Update
                .Set(x => x.PaymentMethod, method)
                .Set(x => x.PaymentStatus, method == "COD" ? "Unpaid" : "Pending")
                .Set(x => x.PaymentId, payment.Id);
            _db.BuyerOrders.UpdateOne(x => x.Id == order.Id, orderUpdate);

            _chat.NotifyChanged(order.AccountId);
            return payment;
        }
    }

    public PaymentTransaction ConfirmPayment(string idOrCode, ConfirmPaymentRequest? request = null)
    {
        request ??= new ConfirmPaymentRequest();
        lock (PrivateXmlStore.Gate)
        {
            var payment = GetByIdOrCode(idOrCode)
                ?? throw new InvalidOperationException($"Không tìm thấy giao dịch thanh toán '{idOrCode}'.");

            if (payment.Status == "Paid") return payment;
            if (payment.Status is "Cancelled" or "Refunded")
                throw new InvalidOperationException($"Giao dịch đang ở trạng thái '{payment.Status}', không thể xác nhận thanh toán.");

            if (request.PaidAmount.HasValue && request.PaidAmount.Value != payment.Amount)
                throw new InvalidOperationException($"Số tiền thanh toán ({request.PaidAmount.Value:N0} ₫) không khớp với số tiền cần thu ({payment.Amount:N0} ₫).");

            var now = DateTimeOffset.UtcNow;
            var txRef = string.IsNullOrWhiteSpace(request.TransactionRef)
                ? $"TXN-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}"
                : request.TransactionRef.Trim();
            var provider = string.IsNullOrWhiteSpace(request.Provider) ? payment.Provider : request.Provider.Trim();
            var actor = string.IsNullOrWhiteSpace(request.ConfirmedBy) ? "Postman/API" : request.ConfirmedBy.Trim();
            var message = string.IsNullOrWhiteSpace(request.Note)
                ? $"Xác nhận thanh toán thành công (Mã tham chiếu: {txRef})."
                : request.Note.Trim();

            payment.Status = "Paid";
            payment.PaidAt = now;
            payment.TransactionRef = txRef;
            payment.Provider = provider;
            if (!string.IsNullOrWhiteSpace(request.Note)) payment.Note = request.Note.Trim();
            payment.History.Add(new PaymentEvent("Paid", message, now, actor));

            _db.Payments.ReplaceOne(x => x.Id == payment.Id, payment);

            var orderUpdate = Builders<BuyerOrderDocument>.Update
                .Set(x => x.PaymentStatus, "Paid")
                .Set(x => x.PaymentId, payment.Id)
                .Set(x => x.PaymentMethod, payment.Method)
                .Set(x => x.PaidAt, now);
            _db.BuyerOrders.UpdateOne(x => x.Id == payment.OrderId, orderUpdate);

            if (!string.IsNullOrWhiteSpace(payment.AccountId)) _chat.NotifyChanged(payment.AccountId);
            return payment;
        }
    }

    public PaymentTransaction HandleWebhook(PaymentWebhookRequest request, string? secretHeader)
    {
        if (!string.Equals(secretHeader?.Trim(), _settings.WebhookSecret, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Header 'x-webhook-secret' không hợp lệ.");

        PaymentTransaction? payment = null;
        if (!string.IsNullOrWhiteSpace(request.PaymentCode))
            payment = GetByIdOrCode(request.PaymentCode);
        if (payment == null && !string.IsNullOrWhiteSpace(request.OrderId))
            payment = GetByOrderId(request.OrderId).FirstOrDefault(x => x.Status == "Pending") ?? GetLatestForOrder(request.OrderId);

        if (payment == null)
            throw new InvalidOperationException("Không tìm thấy giao dịch thanh toán tương ứng với paymentCode hoặc orderId.");

        var normalizedStatus = (request.Status ?? "Paid").Trim();
        if (string.Equals(normalizedStatus, "Paid", StringComparison.OrdinalIgnoreCase))
        {
            return ConfirmPayment(payment.Id, new ConfirmPaymentRequest
            {
                TransactionRef = request.TransactionRef,
                Provider = request.Provider ?? payment.Provider,
                PaidAmount = request.Amount > 0 ? request.Amount : null,
                Note = string.IsNullOrWhiteSpace(request.Note) ? "Xác nhận tự động qua Webhook thanh toán." : request.Note,
                ConfirmedBy = "Webhook"
            });
        }

        if (string.Equals(normalizedStatus, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            lock (PrivateXmlStore.Gate)
            {
                var now = DateTimeOffset.UtcNow;
                payment.Status = "Failed";
                payment.TransactionRef = request.TransactionRef ?? payment.TransactionRef;
                payment.History.Add(new PaymentEvent("Failed", request.Note ?? "Cổng thanh toán báo giao dịch thất bại.", now, "Webhook"));
                _db.Payments.ReplaceOne(x => x.Id == payment.Id, payment);
                _db.BuyerOrders.UpdateOne(x => x.Id == payment.OrderId, Builders<BuyerOrderDocument>.Update.Set(x => x.PaymentStatus, "Failed"));
                if (!string.IsNullOrWhiteSpace(payment.AccountId)) _chat.NotifyChanged(payment.AccountId);
                return payment;
            }
        }

        throw new InvalidOperationException("Trạng thái webhook phải là 'Paid' hoặc 'Failed'.");
    }

    public PaymentTransaction CancelPayment(string idOrCode, CancelPaymentRequest? request = null)
    {
        lock (PrivateXmlStore.Gate)
        {
            var payment = GetByIdOrCode(idOrCode)
                ?? throw new InvalidOperationException($"Không tìm thấy giao dịch thanh toán '{idOrCode}'.");

            if (payment.Status != "Pending")
                throw new InvalidOperationException($"Chỉ có thể hủy giao dịch đang chờ (Pending). Trạng thái hiện tại: {payment.Status}.");

            var now = DateTimeOffset.UtcNow;
            payment.Status = "Cancelled";
            payment.History.Add(new PaymentEvent("Cancelled", request?.Reason?.Trim() ?? "Đã hủy giao dịch thanh toán.", now, "API"));
            _db.Payments.ReplaceOne(x => x.Id == payment.Id, payment);

            _db.BuyerOrders.UpdateOne(x => x.Id == payment.OrderId, Builders<BuyerOrderDocument>.Update.Set(x => x.PaymentStatus, "Cancelled"));
            if (!string.IsNullOrWhiteSpace(payment.AccountId)) _chat.NotifyChanged(payment.AccountId);
            return payment;
        }
    }

    public PaymentTransaction RefundPayment(string idOrCode, RefundPaymentRequest? request = null)
    {
        lock (PrivateXmlStore.Gate)
        {
            var payment = GetByIdOrCode(idOrCode)
                ?? throw new InvalidOperationException($"Không tìm thấy giao dịch thanh toán '{idOrCode}'.");

            if (payment.Status != "Paid")
                throw new InvalidOperationException($"Chỉ có thể hoàn tiền cho giao dịch đã thanh toán (Paid). Trạng thái hiện tại: {payment.Status}.");

            var now = DateTimeOffset.UtcNow;
            payment.Status = "Refunded";
            payment.RefundedAt = now;
            payment.History.Add(new PaymentEvent("Refunded", request?.Reason?.Trim() ?? "Đã hoàn tiền giao dịch.", now, request?.RefundedBy ?? "Admin/API"));
            _db.Payments.ReplaceOne(x => x.Id == payment.Id, payment);

            _db.BuyerOrders.UpdateOne(x => x.Id == payment.OrderId, Builders<BuyerOrderDocument>.Update.Set(x => x.PaymentStatus, "Refunded"));
            if (!string.IsNullOrWhiteSpace(payment.AccountId)) _chat.NotifyChanged(payment.AccountId);
            return payment;
        }
    }
}
