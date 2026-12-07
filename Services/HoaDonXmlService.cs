using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services
{
    public class HoaDonXmlService
    {
        private readonly string _xmlPath;
        private readonly string _xsdPath;
        private readonly MongoDbContext _db;

        public HoaDonXmlService(IWebHostEnvironment env, MongoDbContext db)
        {
            _xmlPath = Path.Combine(env.ContentRootPath, "Data", "HoaDon.xml");
            _xsdPath = Path.Combine(env.ContentRootPath, "Data", "HoaDon.xsd");
            _db = db;
        }

        public string GetXmlPath() => _xmlPath;
        public string GetXsdPath() => _xsdPath;

        public List<HoaDonModel> GetAll()
        {
            return _db.Invoices.Find(FilterDefinition<InvoiceDocument>.Empty)
                .ToList()
                .Select(MapToModel)
                .OrderByDescending(x => x.NgayLap)
                .ToList();
        }

        public HoaDonModel? GetById(string maHd)
        {
            var doc = _db.Invoices.Find(x => x.MaHD == maHd).FirstOrDefault();
            return doc != null ? MapToModel(doc) : null;
        }

        public (bool Success, string Message, string MaHD, ValidationResultModel? Validation) CreateInvoice(CreateHoaDonInputModel input)
        {
            try
            {
                if (!Guid.TryParse(input.CheckoutToken, out _))
                    throw new InvalidOperationException("Mã phiên lập hóa đơn không hợp lệ. Hãy mở lại màn hình POS.");
                if (!input.PaymentConfirmed || input.PaymentMethod is not ("Cash" or "BankTransfer"))
                    throw new InvalidOperationException("Xác nhận thanh toán và chọn tiền mặt hoặc chuyển khoản trước khi xuất hóa đơn.");
                if (input.Items == null || input.Items.Count is < 1 or > 100 || input.Items.Any(x => x.SoLuong is < 1 or > 999))
                    throw new InvalidOperationException("Chọn từ 1 đến 100 phiên bản, số lượng mỗi phiên bản từ 1 đến 999.");

                lock (PrivateXmlStore.Gate)
                {
                    var existing = _db.Invoices.Find(x => x.CheckoutToken == input.CheckoutToken).FirstOrDefault();
                    if (existing != null)
                        return (true, "Hóa đơn này đã được lưu trước đó.", existing.MaHD, null);

                    var allInvoices = _db.Invoices.Find(FilterDefinition<InvoiceDocument>.Empty).ToList();
                    var nextId = allInvoices
                        .Select(x => int.TryParse((x.MaHD ?? "").Replace("HD", ""), out var id) ? id : 0)
                        .DefaultIfEmpty(0).Max() + 1;

                    var invoice = new HoaDonModel
                    {
                        MaHD = $"HD{nextId:D3}",
                        CheckoutToken = input.CheckoutToken,
                        PaymentMethod = input.PaymentMethod,
                        NgayLap = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime,
                        KhachHang = new KhachHangModel { TenKH = input.TenKH.Trim(), SoDienThoai = input.SoDienThoai.Trim(), DiaChi = input.DiaChi.Trim() },
                        NhanVien = input.NhanVien,
                        GhiChu = input.GhiChu
                    };

                    var lines = input.Items.GroupBy(x => x.MaSP, StringComparer.OrdinalIgnoreCase)
                        .Select(group => new
                        {
                            Id = group.Key,
                            Quantity = group.Sum(x => x.SoLuong),
                            Codes = group.SelectMany(x => x.UnitCodes ?? []).Select(StockUnitService.Normalize).ToList()
                        }).ToList();

                    var products = _db.Products.Find(FilterDefinition<ProductDocument>.Empty).ToList();
                    var usedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var line in lines)
                    {
                        var phone = products.FirstOrDefault(x => string.Equals(x.MaSP, line.Id, StringComparison.OrdinalIgnoreCase));
                        if (phone == null) throw new InvalidOperationException($"Sản phẩm {line.Id} không còn tồn tại.");
                        if (line.Quantity > 999 || phone.SoLuongTon < line.Quantity)
                            throw new InvalidOperationException($"Sản phẩm {phone.TenSP} không đủ tồn kho cho số lượng đã chọn.");
                        if (line.Codes.Count != line.Quantity)
                            throw new InvalidOperationException($"Cần quét đủ {line.Quantity} mã IMEI/serial cho {phone.TenSP} trước khi xuất hóa đơn.");

                        var canonicalCodes = new List<string>();
                        foreach (var code in line.Codes)
                        {
                            var unit = StockUnitService.FindDocument(_db, code)
                                ?? throw new InvalidOperationException($"Mã máy {code} chưa được đăng ký trong kho.");
                            if (!string.Equals(unit.ProductId, phone.MaSP, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException($"Mã máy {code} không thuộc phiên bản đang chọn.");
                            if (unit.Status != "Available")
                                throw new InvalidOperationException($"Máy {code} đã bán hoặc đang được giữ cho một đơn trực tuyến. Không thể bán lại.");
                            if (!usedCodes.Add(unit.Code))
                                throw new InvalidOperationException($"Máy {unit.Code} được quét trùng trong hóa đơn.");
                            canonicalCodes.Add(unit.Code);
                        }

                        invoice.ChiTiet.Add(new ChiTietHoaDonModel
                        {
                            MaSP = phone.MaSP,
                            TenSP = phone.TenSP,
                            SoLuong = line.Quantity,
                            UnitCodes = canonicalCodes,
                            DonGia = phone.GiaBan
                        });
                    }

                    invoice.TongTien = invoice.ChiTiet.Sum(x => x.ThanhTien);

                    _db.Invoices.InsertOne(MapToDocument(invoice));

                    foreach (var line in invoice.ChiTiet)
                    {
                        var phone = products.First(x => x.MaSP == line.MaSP);
                        var newStock = phone.SoLuongTon - line.SoLuong;
                        _db.Products.UpdateOne(x => x.MaSP == line.MaSP, Builders<ProductDocument>.Update.Set(x => x.SoLuongTon, newStock));
                        foreach (var code in line.UnitCodes)
                        {
                            StockUnitService.MarkSold(_db, code, invoice.MaHD, "POS", line.DonGia, invoice.NhanVien);
                        }
                    }

                    return (true, $"Đã lưu hóa đơn {invoice.MaHD} vào MongoDB và cập nhật tồn kho.", invoice.MaHD, new ValidationResultModel { IsValid = true });
                }
            }
            catch (InvalidOperationException error)
            {
                return (false, error.Message, "", null);
            }
        }

        private static HoaDonModel MapToModel(InvoiceDocument doc) => new()
        {
            MaHD = doc.MaHD,
            CheckoutToken = doc.CheckoutToken,
            PaymentMethod = doc.PaymentMethod,
            NgayLap = doc.NgayLap,
            KhachHang = doc.KhachHang ?? new KhachHangModel(),
            NhanVien = doc.NhanVien,
            ChiTiet = doc.ChiTiet ?? [],
            TongTien = doc.TongTien,
            GhiChu = doc.GhiChu
        };

        private static InvoiceDocument MapToDocument(HoaDonModel m) => new()
        {
            MaHD = m.MaHD,
            CheckoutToken = m.CheckoutToken,
            PaymentMethod = m.PaymentMethod,
            NgayLap = m.NgayLap,
            KhachHang = m.KhachHang,
            NhanVien = m.NhanVien,
            ChiTiet = m.ChiTiet,
            TongTien = m.TongTien,
            GhiChu = m.GhiChu ?? ""
        };
    }
}
