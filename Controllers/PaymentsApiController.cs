using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;
using QuanLyBanDienThoai.Services;

namespace QuanLyBanDienThoai.Controllers;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsApiController(
    PaymentService payments,
    CustomerOrderService orders,
    DienThoaiXmlService phones,
    MongoDbContext db) : ControllerBase
{
    /// <summary>
    /// Kiểm tra tình trạng kết nối MongoDB (NoSQL) và thống kê số lượng bản ghi.
    /// </summary>
    [HttpGet("health")]
    public IActionResult Health()
    {
        return Ok(new
        {
            database = db.DatabaseName,
            engine = "MongoDB (NoSQL)",
            status = "Connected",
            collections = new
            {
                products = db.Products.CountDocuments(FilterDefinition<ProductDocument>.Empty),
                phoneDetails = db.PhoneDetails.CountDocuments(FilterDefinition<PhoneDetailDocument>.Empty),
                orders = db.BuyerOrders.CountDocuments(FilterDefinition<BuyerOrderDocument>.Empty),
                payments = db.Payments.CountDocuments(FilterDefinition<PaymentTransaction>.Empty),
                invoices = db.Invoices.CountDocuments(FilterDefinition<InvoiceDocument>.Empty),
                vouchers = db.Vouchers.CountDocuments(FilterDefinition<VoucherDocument>.Empty),
                accounts = db.Accounts.CountDocuments(FilterDefinition<AccountDocument>.Empty),
                news = db.News.CountDocuments(FilterDefinition<NewsDocument>.Empty),
                advertisements = db.Advertisements.CountDocuments(FilterDefinition<AdvertisementDocument>.Empty)
            }
        });
    }

    /// <summary>
    /// Lấy danh sách đơn hàng hiện có trong MongoDB để lấy mã orderId test trên Postman.
    /// </summary>
    [HttpGet("orders")]
    public IActionResult ListOrders()
    {
        var list = orders.GetAll().Take(20).Select(o => new
        {
            o.Id,
            o.CustomerName,
            o.Phone,
            o.Status,
            o.PaymentMethod,
            o.PaymentStatus,
            o.PaymentId,
            o.Total,
            o.CreatedAt
        });
        return Ok(new { count = list.Count(), items = list });
    }

    /// <summary>
    /// Tạo nhanh 1 đơn hàng mẫu trong MongoDB để test toàn bộ luồng thanh toán trên Postman.
    /// </summary>
    [HttpPost("demo-order")]
    public IActionResult CreateDemoOrder([FromBody] DemoOrderRequest? input)
    {
        var product = string.IsNullOrWhiteSpace(input?.ProductId)
            ? phones.GetAll().FirstOrDefault(x => x.SoLuongTon > 0)
            : phones.GetById(input.ProductId);

        if (product == null)
            return BadRequest(new { error = "Không tìm thấy sản phẩm còn hàng trong MongoDB để tạo đơn mẫu." });

        var quantity = Math.Clamp(input?.Quantity ?? 1, 1, Math.Min(5, product.SoLuongTon));
        var method = string.IsNullOrWhiteSpace(input?.PaymentMethod) ? "BankTransfer" : input.PaymentMethod.Trim();
        var now = DateTimeOffset.UtcNow;

        var doc = new BuyerOrderDocument
        {
            Id = $"DH-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}",
            AccountId = "postman-demo",
            CheckoutToken = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            Status = "Pending",
            CustomerName = string.IsNullOrWhiteSpace(input?.CustomerName) ? "Khách hàng Postman" : input.CustomerName.Trim(),
            Phone = string.IsNullOrWhiteSpace(input?.Phone) ? "0909123456" : input.Phone.Trim(),
            Address = string.IsNullOrWhiteSpace(input?.Address) ? "123 Nguyễn Văn Linh, Quận 7, TP.HCM" : input.Address.Trim(),
            Note = "Đơn hàng tạo từ Postman API để kiểm thử thanh toán",
            PaymentMethod = method,
            PaymentStatus = method == "COD" ? "Unpaid" : "Pending",
            Items =
            [
                new BuyerOrderItem
                {
                    ProductId = product.MaSP,
                    Name = product.TenSP,
                    Image = product.HinhAnh,
                    Options = product.ThongSo.BoNhoTrong,
                    UnitPrice = product.GiaBan,
                    Quantity = quantity
                }
            ],
            History = [new OrderEvent("Pending", now)]
        };

        db.BuyerOrders.InsertOne(doc);
        var order = CustomerOrderService.Map(doc);
        return Created($"/api/payments/order/{order.Id}", new
        {
            message = "Đã tạo đơn hàng mẫu trong MongoDB thành công.",
            order = new
            {
                order.Id,
                order.CustomerName,
                order.Phone,
                order.PaymentMethod,
                order.PaymentStatus,
                order.Total,
                order.Items
            }
        });
    }

    /// <summary>
    /// Danh sách giao dịch thanh toán (hỗ trợ lọc theo status, method, orderId).
    /// </summary>
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? status = null, [FromQuery] string? method = null, [FromQuery] string? orderId = null)
    {
        var list = payments.GetAll(status, method, orderId);
        return Ok(new { count = list.Count, items = list });
    }

    /// <summary>
    /// Tra cứu chi tiết giao dịch thanh toán theo PaymentId hoặc PaymentCode.
    /// </summary>
    [HttpGet("{id}")]
    public IActionResult GetById(string id)
    {
        var payment = payments.GetByIdOrCode(id);
        if (payment == null) return NotFound(new { error = $"Không tìm thấy giao dịch thanh toán '{id}'." });
        return Ok(payment);
    }

    /// <summary>
    /// Tra cứu tất cả giao dịch thanh toán theo mã đơn hàng.
    /// </summary>
    [HttpGet("order/{orderId}")]
    public IActionResult GetByOrder(string orderId)
    {
        var list = payments.GetByOrderId(orderId);
        return Ok(new { orderId, count = list.Count, items = list });
    }

    /// <summary>
    /// Khởi tạo giao dịch thanh toán mới cho một đơn hàng.
    /// </summary>
    [HttpPost]
    public IActionResult Create([FromBody] CreatePaymentRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        try
        {
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var payment = payments.CreatePayment(request, baseUrl);
            return CreatedAtAction(nameof(GetById), new { id = payment.Id }, new
            {
                message = "Khởi tạo giao dịch thanh toán thành công.",
                payment
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Xác nhận giao dịch thanh toán đã hoàn tất.
    /// </summary>
    [HttpPost("{id}/confirm")]
    public IActionResult Confirm(string id, [FromBody] ConfirmPaymentRequest? request)
    {
        try
        {
            var payment = payments.ConfirmPayment(id, request);
            return Ok(new
            {
                message = "Xác nhận thanh toán thành công.",
                payment
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Webhook nhận thông báo thanh toán tự động (cần header x-webhook-secret).
    /// </summary>
    [HttpPost("webhook")]
    public IActionResult Webhook([FromBody] PaymentWebhookRequest request, [FromHeader(Name = "x-webhook-secret")] string? secret)
    {
        try
        {
            var payment = payments.HandleWebhook(request, secret);
            return Ok(new
            {
                message = $"Webhook xử lý thành công. Trạng thái mới: {payment.Status}.",
                payment
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Hủy giao dịch thanh toán đang chờ (Pending).
    /// </summary>
    [HttpPost("{id}/cancel")]
    public IActionResult Cancel(string id, [FromBody] CancelPaymentRequest? request)
    {
        try
        {
            var payment = payments.CancelPayment(id, request);
            return Ok(new
            {
                message = "Đã hủy giao dịch thanh toán.",
                payment
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Hoàn tiền cho giao dịch đã thanh toán (Paid).
    /// </summary>
    [HttpPost("{id}/refund")]
    public IActionResult Refund(string id, [FromBody] RefundPaymentRequest? request)
    {
        try
        {
            var payment = payments.RefundPayment(id, request);
            return Ok(new
            {
                message = "Đã hoàn tiền giao dịch thanh toán.",
                payment
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}

public sealed class DemoOrderRequest
{
    public string? ProductId { get; set; }
    public int Quantity { get; set; } = 1;
    public string? PaymentMethod { get; set; } = "BankTransfer";
    public string? CustomerName { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
}
