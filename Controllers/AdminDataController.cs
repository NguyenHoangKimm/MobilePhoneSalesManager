using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuanLyBanDienThoai.Models;
using QuanLyBanDienThoai.Services;

namespace QuanLyBanDienThoai.Controllers;

[Authorize(Roles = "Admin"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AdminDataController(
    DienThoaiXmlService phones,
    HoaDonXmlService invoices,
    XmlValidationService validation,
    PrivateXmlStore store,
    XmlSqlConverterService sqlConverter) : Controller
{
    public IActionResult Index()
    {
        lock (PrivateXmlStore.Gate)
        {
            _ = store.Read("BuyerOrders.xml", "Orders", _ => true);
            return View(new List<DataFileStatus> {
                Inspect("products", "Danh mục sản phẩm", phones.GetXmlPath(), phones.GetXsdPath(), "DienThoai"),
                Inspect("invoices", "Hóa đơn tại quầy", invoices.GetXmlPath(), invoices.GetXsdPath(), "HoaDon"),
                Inspect("variants", "Phiên bản & thông số mở rộng", store.PathFor("MobileStoreDatabase.xml"), store.PathFor("MobileStoreDatabase.xsd"), "Product"),
                Inspect("vouchers", "Mã & thẻ giảm giá", store.PathFor("Vouchers.xml"), store.PathFor("Vouchers.xsd"), "Voucher"),
                Inspect("orders", "Đơn hàng trực tuyến", store.PathFor("BuyerOrders.xml"), store.PathFor("BuyerOrders.xsd"), "Order"),
                Inspect("ads", "Banner quảng cáo", store.PathFor("QuangCao.xml"), store.PathFor("QuangCao.xsd"), "QuangCao"),
                Inspect("news", "Tin tức công nghệ", store.PathFor("TinTuc.xml"), store.PathFor("TinTuc.xsd"), "TinTuc")
            });
        }
    }

    public IActionResult Download(string id)
    {
        var files = Resolve(id);
        if (files == null) return NotFound();
        var path = files.Value.Xml;
        lock (PrivateXmlStore.Gate)
        {
            _ = store.Read("BuyerOrders.xml", "Orders", _ => true);
            if (!System.IO.File.Exists(path)) return NotFound();
            return File(System.IO.File.ReadAllBytes(path), "application/xml", Path.GetFileName(path));
        }
    }

    public IActionResult Validation(string id)
    {
        var files = Resolve(id);
        if (files == null) return NotFound();
        lock (PrivateXmlStore.Gate) return View(validation.ValidateXml(files.Value.Xml, files.Value.Schema));
    }

    [HttpGet]
    public IActionResult SqlConverter(string dataset = "products")
    {
        var exportResult = sqlConverter.ExportXmlToSql(dataset);
        ViewBag.Dataset = exportResult.DatasetKey;
        ViewBag.ExportResult = exportResult;
        return View();
    }

    [HttpGet]
    public IActionResult DownloadSql(string dataset = "products")
    {
        var exportResult = sqlConverter.ExportXmlToSql(dataset);
        if (!exportResult.Success)
        {
            TempData["ErrorMessage"] = exportResult.Message;
            return RedirectToAction(nameof(SqlConverter), new { dataset });
        }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(exportResult.SqlScript)).ToArray();
        return File(bytes, "application/sql; charset=utf-8", $"{exportResult.DatasetKey}_SqlServer.sql");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportSqlToXml(string dataset, string? sqlContent, IFormFile? sqlFile, bool applyToSystem = false)
    {
        if (sqlFile != null && sqlFile.Length > 0)
        {
            using var reader = new StreamReader(sqlFile.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            sqlContent = await reader.ReadToEndAsync();
        }

        var exportResult = sqlConverter.ExportXmlToSql(dataset);
        var importResult = sqlConverter.ConvertSqlToXml(dataset, sqlContent ?? "");

        if (applyToSystem)
        {
            if (importResult.Success)
            {
                var (applied, applyMsg) = sqlConverter.ApplyXmlToDataset(dataset, importResult.XmlContent);
                if (applied)
                {
                    TempData["SuccessMessage"] = applyMsg;
                    exportResult = sqlConverter.ExportXmlToSql(dataset);
                }
                else
                {
                    TempData["ErrorMessage"] = applyMsg;
                }
            }
            else
            {
                TempData["ErrorMessage"] = importResult.Message;
            }
        }

        ViewBag.Dataset = exportResult.DatasetKey;
        ViewBag.ExportResult = exportResult;
        ViewBag.ImportResult = importResult;
        ViewBag.SqlInput = sqlContent ?? "";
        return View("SqlConverter");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult DownloadConvertedXml(string dataset, string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent)) return RedirectToAction(nameof(SqlConverter), new { dataset });
        var bytes = Encoding.UTF8.GetBytes(xmlContent);
        return File(bytes, "application/xml; charset=utf-8", $"{dataset}_converted.xml");
    }

    private (string Xml, string Schema)? Resolve(string id) => id switch
    {
        "products" => (phones.GetXmlPath(), phones.GetXsdPath()),
        "invoices" => (invoices.GetXmlPath(), invoices.GetXsdPath()),
        "variants" => (store.PathFor("MobileStoreDatabase.xml"), store.PathFor("MobileStoreDatabase.xsd")),
        "vouchers" => (store.PathFor("Vouchers.xml"), store.PathFor("Vouchers.xsd")),
        "orders" => (store.PathFor("BuyerOrders.xml"), store.PathFor("BuyerOrders.xsd")),
        "ads" => (store.PathFor("QuangCao.xml"), store.PathFor("QuangCao.xsd")),
        "news" => (store.PathFor("TinTuc.xml"), store.PathFor("TinTuc.xsd")),
        _ => null
    };

    private DataFileStatus Inspect(string key, string name, string path, string schema, string element)
    {
        var file = new FileInfo(path);
        var result = validation.ValidateXml(path, schema);
        var count = 0;
        try { if (file.Exists) count = System.Xml.Linq.XDocument.Load(path).Root?.Descendants(element).Count() ?? 0; }
        catch (System.Xml.XmlException) { }
        return new(key, name, count, file.Exists ? file.Length : 0, file.Exists ? new DateTimeOffset(file.LastWriteTimeUtc) : null, result);
    }
}
