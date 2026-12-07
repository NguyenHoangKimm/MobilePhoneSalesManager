using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuanLyBanDienThoai.Models;
using QuanLyBanDienThoai.Services;

namespace QuanLyBanDienThoai.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class OrdersController(CustomerOrderService orders, PaymentService payments) : Controller
{
    private string AccountId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [Authorize(Roles = "User")]
    public IActionResult Index() => View(orders.GetAll(AccountId));

    [Authorize(Roles = "Admin")]
    public IActionResult Manage() => View("Index", orders.GetAll());

    public IActionResult Details(string id)
    {
        var order = orders.Get(id);
        if (order == null || (!User.IsInRole("Admin") && order.AccountId != AccountId)) return NotFound();
        ViewBag.Payment = payments.GetLatestForOrder(order.Id);
        return View(order);
    }

    [Authorize(Roles = "User"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult Quote(CartQuoteInput input)
    {
        if (!ModelState.IsValid) return BadRequest(new { error = "Giỏ hàng hoặc mã giảm giá chưa hợp lệ." });
        try { return Json(orders.Quote(AccountId, input.Items, input.VoucherCode)); }
        catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); }
    }

    [Authorize(Roles = "User"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(CustomerOrderRequestModel input)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var order = orders.Create(AccountId, input);
                if (order.PaymentMethod != "COD")
                {
                    var baseUrl = $"{Request.Scheme}://{Request.Host}";
                    payments.CreatePayment(new CreatePaymentRequest
                    {
                        OrderId = order.Id,
                        Method = order.PaymentMethod,
                        Note = "Tự động khởi tạo khi đặt hàng trực tuyến"
                    }, baseUrl);
                }
                TempData["OrderCreated"] = order.Id;
                return RedirectToAction(nameof(Details), new { id = order.Id });
            }
            catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        }
        return View("~/Views/DienThoai/Cart.cshtml", input);
    }

    [Authorize(Roles = "User"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult CreatePayment(string id, string method = "BankTransfer")
    {
        var order = orders.Get(id);
        if (order == null || order.AccountId != AccountId) return NotFound();
        try
        {
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var payment = payments.CreatePayment(new CreatePaymentRequest { OrderId = order.Id, Method = method }, baseUrl);
            TempData["SuccessMessage"] = $"Đã tạo giao dịch thanh toán {payment.PaymentCode}.";
        }
        catch (InvalidOperationException ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult ConfirmPayment(string id, string? transactionRef)
    {
        try
        {
            var latest = payments.GetLatestForOrder(id);
            if (latest == null)
            {
                var order = orders.Get(id) ?? throw new InvalidOperationException("Không tìm thấy đơn hàng.");
                latest = payments.CreatePayment(new CreatePaymentRequest { OrderId = order.Id, Method = order.PaymentMethod });
            }
            payments.ConfirmPayment(latest.Id, new ConfirmPaymentRequest
            {
                TransactionRef = transactionRef,
                ConfirmedBy = User.Identity?.Name ?? "Admin",
                Note = "Xác nhận thanh toán bởi quản trị viên"
            });
            TempData["SuccessMessage"] = "Đã xác nhận thanh toán cho đơn hàng.";
        }
        catch (InvalidOperationException ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = "User"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult Cancel(string id)
    {
        try { orders.ChangeStatus(id, "Cancelled", AccountId); TempData["SuccessMessage"] = "Đã hủy đơn hàng."; }
        catch (InvalidOperationException ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public IActionResult UpdateStatus(string id, string status)
    {
        try { orders.ChangeStatus(id, status); TempData["SuccessMessage"] = "Đã cập nhật đơn hàng."; }
        catch (InvalidOperationException ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }
}
