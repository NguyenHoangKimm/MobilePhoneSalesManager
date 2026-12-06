using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuanLyBanDienThoai.Models;
using QuanLyBanDienThoai.Services;

namespace QuanLyBanDienThoai.Controllers
{
    public class TinTucController : Controller
    {
        private readonly TinTucXmlService _tinTucService;

        public TinTucController(TinTucXmlService tinTucService)
        {
            _tinTucService = tinTucService;
        }

        public IActionResult Index(string? keyword, string? category = "ALL")
        {
            ViewBag.Keyword = keyword ?? "";
            ViewBag.CurrentCategory = category ?? "ALL";

            var items = _tinTucService.SearchAndFilter(keyword, category);
            ViewBag.HotNews = _tinTucService.GetHotNews(3);
            return View(items);
        }

        public IActionResult Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var article = _tinTucService.GetById(id);
            if (article == null) return NotFound();

            _tinTucService.IncrementViews(id);

            var related = _tinTucService.GetAll()
                .Where(x => x.MaTT != id && (x.DanhMuc == article.DanhMuc || x.NoiBat))
                .Take(4)
                .ToList();

            ViewBag.RelatedNews = related;
            return View(article);
        }

        [Authorize(Roles = "Admin"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Manage()
        {
            var items = _tinTucService.GetAll().OrderByDescending(x => x.NgayDang).ToList();
            return View(items);
        }

        [Authorize(Roles = "Admin"), HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Create() => Editor(new TinTucModel
        {
            NgayDang = DateTime.Now,
            DanhMuc = "Tin công nghệ",
            TacGia = User.FindFirst("DisplayName")?.Value ?? "Ban biên tập"
        }, false);

        [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
        public IActionResult Create(TinTucModel model)
        {
            if (!ModelState.IsValid) return Editor(model, false);
            try
            {
                _tinTucService.Add(model);
                TempData["SuccessMessage"] = $"Đã thêm bài viết {model.MaTT}.";
                return RedirectToAction(nameof(Manage));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return Editor(model, false);
            }
        }

        [Authorize(Roles = "Admin"), HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var article = _tinTucService.GetById(id);
            return article == null ? NotFound() : Editor(article, true);
        }

        [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
        public IActionResult Save(TinTucModel model)
        {
            if (!ModelState.IsValid) return Editor(model, true);
            try
            {
                if (!_tinTucService.Update(model)) return NotFound();
                TempData["SuccessMessage"] = $"Đã cập nhật bài viết {model.MaTT}.";
                return RedirectToAction(nameof(Manage));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return Editor(model, true);
            }
        }

        [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
        public IActionResult ToggleFeatured(string id, bool featured)
        {
            if (!_tinTucService.SetFeatured(id, featured)) return NotFound();
            TempData["SuccessMessage"] = featured ? "Đã đánh dấu bài viết nổi bật." : "Đã bỏ nổi bật bài viết.";
            return RedirectToAction(nameof(Manage));
        }

        [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
        public IActionResult Delete(string id)
        {
            if (_tinTucService.Delete(id)) TempData["SuccessMessage"] = "Đã xóa bài viết.";
            else TempData["ErrorMessage"] = "Bài viết không còn tồn tại.";
            return RedirectToAction(nameof(Manage));
        }

        private ViewResult Editor(TinTucModel model, bool editing)
        {
            ViewData["EditingNews"] = editing;
            ViewData["Title"] = editing ? $"Chỉnh sửa bài viết {model.MaTT}" : "Thêm bài viết mới";
            return View("Form", model);
        }
    }
}
