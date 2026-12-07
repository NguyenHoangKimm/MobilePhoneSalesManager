using System.Globalization;
using System.Xml.Linq;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

/// <summary>
/// Tự động nạp dữ liệu từ các tệp XML cũ trong thư mục Data/ vào MongoDB khi collection còn trống.
/// </summary>
public sealed class MongoDataSeeder(MongoDbContext db, IWebHostEnvironment env, ILogger<MongoDataSeeder> logger)
{
    private string DataPath(string fileName) => Path.Combine(env.ContentRootPath, "Data", fileName);

    public void SeedFromXmlIfEmpty()
    {
        try
        {
            SeedProducts();
            SeedPhoneDetails();
            SeedReviews();
            SeedInvoices();
            SeedAccounts();
            SeedOrders();
            SeedStockUnits();
            SeedVouchers();
            SeedSupportChats();
            SeedAdvertisements();
            SeedNews();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi đồng bộ dữ liệu XML ban đầu sang MongoDB.");
        }
    }

    private void SeedProducts()
    {
        if (db.Products.CountDocuments(FilterDefinition<ProductDocument>.Empty) > 0) return;
        var path = DataPath("DienThoai.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("DienThoai").Select(el =>
        {
            var ts = el.Element("ThongSoKyThuat");
            return new ProductDocument
            {
                MaSP = el.Element("MaSP")?.Value ?? "",
                TenSP = el.Element("TenSP")?.Value ?? "",
                MaHang = el.Element("MaHang")?.Value ?? "",
                TenHang = el.Element("TenHang")?.Value ?? "",
                GiaBan = decimal.TryParse(el.Element("GiaBan")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var g) ? g : 0,
                SoLuongTon = int.TryParse(el.Element("SoLuongTon")?.Value, out var s) ? s : 0,
                ThongSo = new ThongSoKyThuatModel
                {
                    ManHinh = ts?.Element("ManHinh")?.Value ?? "",
                    RAM = ts?.Element("RAM")?.Value ?? "",
                    BoNhoTrong = ts?.Element("BoNhoTrong")?.Value ?? "",
                    Pin = ts?.Element("Pin")?.Value ?? "",
                    Chip = ts?.Element("Chip")?.Value ?? ""
                },
                HinhAnh = el.Element("HinhAnh")?.Value ?? "",
                MoTa = el.Element("MoTa")?.Value ?? ""
            };
        }).Where(x => !string.IsNullOrWhiteSpace(x.MaSP)).ToList() ?? [];

        if (items.Count > 0)
        {
            db.Products.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} sản phẩm từ DienThoai.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedPhoneDetails()
    {
        if (db.PhoneDetails.CountDocuments(FilterDefinition<PhoneDetailDocument>.Empty) > 0) return;
        var path = DataPath("MobileStoreDatabase.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Descendants("Product").Select(product =>
        {
            var basic = product.Element("BasicInfo");
            var condition = basic?.Element("Condition");
            var color = product.Element("ColorVariant");
            var pricing = product.Element("PricingAndStock");
            var specs = product.Element("Specifications");
            return new PhoneDetailDocument
            {
                ProductId = (string?)product.Attribute("id") ?? "",
                CategoryId = (string?)product.Attribute("categoryId") ?? "",
                Name = (string?)basic?.Element("Name") ?? "",
                Brand = (string?)basic?.Element("Brand") ?? "",
                ModelSeries = (string?)basic?.Element("ModelSeries") ?? "",
                ConditionType = (string?)condition?.Attribute("type") ?? "New",
                ConditionGrade = (string?)condition?.Attribute("grade") ?? "100%",
                ConditionDescription = (string?)condition?.Value ?? "",
                WarrantyMonths = int.TryParse((string?)basic?.Element("WarrantyMonths"), out var w) ? w : 12,
                ColorName = (string?)color?.Element("ColorName") ?? "",
                ColorCode = (string?)color?.Element("ColorCode") ?? "#111827",
                Image = (string?)color?.Element("PrimaryImage") ?? "",
                Gallery = color?.Element("Gallery")?.Elements("Image").Select(x => x.Value).ToList() ?? [],
                OriginalPrice = decimal.TryParse((string?)pricing?.Element("OriginalPrice"), NumberStyles.Any, CultureInfo.InvariantCulture, out var op) ? op : 0,
                SellingPrice = decimal.TryParse((string?)pricing?.Element("SellingPrice"), NumberStyles.Any, CultureInfo.InvariantCulture, out var sp) ? sp : 0,
                StockQuantity = int.TryParse((string?)pricing?.Element("StockQuantity"), out var sq) ? sq : 0,
                Sku = (string?)pricing?.Element("SKU") ?? "",
                IsFeatured = bool.TryParse((string?)pricing?.Element("IsFeatured"), out var f) && f,
                ScreenSize = (string?)specs?.Element("Display")?.Element("ScreenSize") ?? "",
                Resolution = (string?)specs?.Element("Display")?.Element("Resolution") ?? "",
                RAM = (string?)specs?.Element("Performance")?.Element("RAM") ?? "",
                Storage = (string?)specs?.Element("Performance")?.Element("Storage") ?? "",
                Battery = (string?)specs?.Element("BatteryAndCharging")?.Element("CapacityMah") ?? "",
                Camera = (string?)specs?.Element("Camera")?.Element("MainSensor") ?? "",
                ChargingTechnology = (string?)specs?.Element("BatteryAndCharging")?.Element("ChargingTechnology") ?? "",
                Ports = (string?)specs?.Element("DesignAndConnectivity")?.Element("Ports") ?? "",
                Weight = (string?)specs?.Element("DesignAndConnectivity")?.Element("WeightGrams") ?? ""
            };
        }).Where(x => !string.IsNullOrWhiteSpace(x.ProductId)).ToList();

        if (items.Count > 0)
        {
            db.PhoneDetails.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} phiên bản từ MobileStoreDatabase.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedReviews()
    {
        if (db.ProductReviews.CountDocuments(FilterDefinition<ProductReviewDocument>.Empty) > 0) return;
        var path = DataPath("ProductReviews.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Review").Select(x => new ProductReviewDocument
        {
            Id = Guid.NewGuid().ToString("N"),
            ProductId = (string?)x.Element("ProductId") ?? "",
            AccountId = (string?)x.Element("AccountId") ?? "",
            OrderId = (string?)x.Element("OrderId") ?? "",
            CustomerName = (string?)x.Element("CustomerName") ?? "",
            Rating = int.TryParse((string?)x.Element("Rating"), out var r) ? r : 0,
            Content = (string?)x.Element("Content") ?? "",
            CreatedAt = DateTime.TryParse((string?)x.Element("CreatedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) ? dt : DateTime.UtcNow
        }).ToList() ?? [];

        if (items.Count > 0) db.ProductReviews.InsertMany(items);
    }

    private void SeedInvoices()
    {
        if (db.Invoices.CountDocuments(FilterDefinition<InvoiceDocument>.Empty) > 0) return;
        var path = DataPath("HoaDon.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("HoaDon").Select(el =>
        {
            var kh = el.Element("KhachHang");
            return new InvoiceDocument
            {
                MaHD = el.Element("MaHD")?.Value ?? "",
                CheckoutToken = el.Element("CheckoutToken")?.Value ?? "",
                PaymentMethod = el.Element("PaymentMethod")?.Value ?? "Unknown",
                NgayLap = DateTime.TryParse(el.Element("NgayLap")?.Value, out var d) ? d : DateTime.Now,
                KhachHang = new KhachHangModel
                {
                    TenKH = kh?.Element("TenKH")?.Value ?? "",
                    SoDienThoai = kh?.Element("SoDienThoai")?.Value ?? "",
                    DiaChi = kh?.Element("DiaChi")?.Value ?? ""
                },
                NhanVien = el.Element("NhanVien")?.Value ?? "",
                ChiTiet = el.Element("ChiTietHoaDon")?.Elements("ChiTiet").Select(c => new ChiTietHoaDonModel
                {
                    MaSP = c.Element("MaSP")?.Value ?? "",
                    TenSP = c.Element("TenSP")?.Value ?? "",
                    SoLuong = int.TryParse(c.Element("SoLuong")?.Value, out var sl) ? sl : 0,
                    UnitCodes = c.Element("UnitCodes")?.Elements("Code").Select(x => x.Value).ToList() ?? [],
                    DonGia = decimal.TryParse(c.Element("DonGia")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var dg) ? dg : 0
                }).ToList() ?? [],
                TongTien = decimal.TryParse(el.Element("TongTien")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var tt) ? tt : 0,
                GhiChu = el.Element("GhiChu")?.Value ?? ""
            };
        }).Where(x => !string.IsNullOrWhiteSpace(x.MaHD)).ToList() ?? [];

        if (items.Count > 0)
        {
            db.Invoices.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} hóa đơn từ HoaDon.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedAccounts()
    {
        if (db.Accounts.CountDocuments(FilterDefinition<AccountDocument>.Empty) > 0) return;
        var path = DataPath("Accounts.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Account").Select(x => new AccountDocument
        {
            Id = (string?)x.Attribute("id") ?? Guid.NewGuid().ToString("N"),
            Username = (string?)x.Element("Username") ?? "",
            FullName = (string?)x.Element("FullName") ?? "",
            Email = (string?)x.Element("Email") ?? "",
            Phone = (string?)x.Element("Phone") ?? "",
            Address = (string?)x.Element("Address") ?? "",
            Role = (string?)x.Element("Role") ?? "User",
            PasswordHash = (string?)x.Element("PasswordHash") ?? "",
            SecurityStamp = (string?)x.Element("SecurityStamp") ?? "",
            Failures = (int?)x.Element("Failures") ?? 0,
            LockedUntil = DateTimeOffset.TryParse((string?)x.Element("LockedUntil"), out var lu) ? lu : null,
            CreatedAt = DateTimeOffset.TryParse((string?)x.Element("CreatedAt"), out var ca) ? ca : DateTimeOffset.UtcNow
        }).ToList() ?? [];

        if (items.Count > 0)
        {
            db.Accounts.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} tài khoản từ Accounts.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedOrders()
    {
        if (db.BuyerOrders.CountDocuments(FilterDefinition<BuyerOrderDocument>.Empty) > 0) return;
        var path = DataPath("BuyerOrders.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Order").Select(x => new BuyerOrderDocument
        {
            Id = (string?)x.Attribute("id") ?? "",
            AccountId = (string?)x.Attribute("accountId") ?? "",
            CheckoutToken = (string?)x.Attribute("checkoutToken") ?? "",
            CreatedAt = DateTimeOffset.TryParse((string?)x.Attribute("createdAt"), out var ca) ? ca : DateTimeOffset.UtcNow,
            Status = (string?)x.Element("Status") ?? "Pending",
            CustomerName = (string?)x.Element("CustomerName") ?? "",
            Phone = (string?)x.Element("Phone") ?? "",
            Address = (string?)x.Element("Address") ?? "",
            Note = (string?)x.Element("Note") ?? "",
            VoucherCode = (string?)x.Element("VoucherCode") ?? "",
            VoucherTitle = (string?)x.Element("VoucherTitle") ?? "",
            PaymentMethod = (string?)x.Element("PaymentMethod") ?? "COD",
            PaymentStatus = (string?)x.Element("PaymentStatus") ?? "Unpaid",
            Items = x.Element("Items")?.Elements("Item").Select(i => new BuyerOrderItem
            {
                ProductId = (string?)i.Attribute("productId") ?? "",
                Name = (string?)i.Element("Name") ?? "",
                Image = (string?)i.Element("Image") ?? "",
                Options = (string?)i.Element("Options") ?? "",
                UnitPrice = decimal.TryParse((string?)i.Element("UnitPrice"), NumberStyles.Any, CultureInfo.InvariantCulture, out var up) ? up : 0,
                Quantity = int.TryParse((string?)i.Element("Quantity"), out var q) ? q : 0,
                DiscountAmount = decimal.TryParse((string?)i.Element("DiscountAmount"), NumberStyles.Any, CultureInfo.InvariantCulture, out var da) ? da : 0
            }).ToList() ?? [],
            History = x.Element("History")?.Elements("Event").Select(e => new OrderEvent(
                (string?)e.Attribute("status") ?? "Pending",
                DateTimeOffset.TryParse((string?)e.Attribute("at"), out var at) ? at : DateTimeOffset.UtcNow)).ToList() ?? []
        }).Where(x => !string.IsNullOrWhiteSpace(x.Id)).ToList() ?? [];

        if (items.Count > 0)
        {
            db.BuyerOrders.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} đơn hàng từ BuyerOrders.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedStockUnits()
    {
        if (db.StockUnits.CountDocuments(FilterDefinition<StockUnitDocument>.Empty) > 0) return;
        var path = DataPath("StockUnits.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Unit").Select(unit => new StockUnitDocument
        {
            Code = (string?)unit.Attribute("code") ?? "",
            AlternateCode = (string?)unit.Attribute("alternate") ?? "",
            ProductId = (string?)unit.Attribute("productId") ?? "",
            ProductName = (string?)unit.Element("ProductName") ?? "",
            Status = (string?)unit.Attribute("status") ?? "Available",
            RegisteredAt = DateTimeOffset.TryParse((string?)unit.Attribute("registeredAt"), out var ra) ? ra : DateTimeOffset.UtcNow,
            RegisteredBy = (string?)unit.Element("RegisteredBy") ?? "",
            Reference = (string?)unit.Element("Reference") ?? "",
            Channel = (string?)unit.Element("Channel") ?? "",
            SoldAt = DateTimeOffset.TryParse((string?)unit.Element("SoldAt"), out var sa) ? sa : null,
            SalePrice = decimal.TryParse((string?)unit.Element("SalePrice"), NumberStyles.Any, CultureInfo.InvariantCulture, out var sp) ? sp : 0,
            Employee = (string?)unit.Element("Employee") ?? ""
        }).Where(x => !string.IsNullOrWhiteSpace(x.Code)).ToList() ?? [];

        if (items.Count > 0) db.StockUnits.InsertMany(items);
    }

    private void SeedVouchers()
    {
        if (db.Vouchers.CountDocuments(FilterDefinition<VoucherDocument>.Empty) > 0) return;
        var path = DataPath("Vouchers.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Voucher").Select(x => new VoucherDocument
        {
            Code = (string?)x.Attribute("code") ?? "",
            Title = (string?)x.Element("Title") ?? "",
            DiscountType = (string?)x.Element("DiscountType") ?? "FixedAmount",
            DiscountValue = decimal.TryParse((string?)x.Element("DiscountValue"), NumberStyles.Any, CultureInfo.InvariantCulture, out var dv) ? dv : 0,
            MinOrderAmount = decimal.TryParse((string?)x.Element("MinOrderAmount"), NumberStyles.Any, CultureInfo.InvariantCulture, out var mo) ? mo : 0,
            MaxDiscount = decimal.TryParse((string?)x.Element("MaxDiscount"), NumberStyles.Any, CultureInfo.InvariantCulture, out var md) ? md : null,
            StartDate = (string?)x.Element("StartDate") ?? "",
            ExpiryDate = (string?)x.Element("ExpiryDate") ?? "",
            Status = (string?)x.Element("Status") ?? "unused",
            UsageLimit = (int?)x.Element("UsageLimit") ?? 100,
            PerAccountLimit = (int?)x.Element("PerAccountLimit") ?? 1,
            Public = (bool?)x.Element("Public") ?? false,
            Description = (string?)x.Element("Description") ?? "",
            Benefits = (string?)x.Element("Benefits") ?? "",
            ProductIds = x.Element("ProductIds")?.Elements("Id").Select(id => id.Value).ToList() ?? []
        }).Where(x => !string.IsNullOrWhiteSpace(x.Code)).ToList() ?? [];

        if (items.Count > 0)
        {
            db.Vouchers.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} voucher từ Vouchers.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedSupportChats()
    {
        if (db.SupportConversations.CountDocuments(FilterDefinition<SupportConversationDocument>.Empty) > 0) return;
        var path = DataPath("SupportChats.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("Conversation").Select(x => new SupportConversationDocument
        {
            Id = (string?)x.Attribute("id") ?? "",
            Name = (string?)x.Attribute("name") ?? "",
            AdminRead = (long?)x.Attribute("AdminRead") ?? 0,
            CustomerRead = (long?)x.Attribute("CustomerRead") ?? 0,
            ContextVersion = (long?)x.Attribute("ContextVersion") ?? 0,
            Context = MapContext(x.Element("Context")),
            Messages = x.Elements("Message").Select(m => new SupportMessageDocument
            {
                Id = (long?)m.Attribute("id") ?? 0,
                Role = (string?)m.Attribute("role") ?? "User",
                Name = (string?)m.Attribute("name") ?? "",
                ClientId = (string?)m.Attribute("clientId") ?? "",
                At = DateTimeOffset.TryParse((string?)m.Attribute("at"), out var at) ? at : DateTimeOffset.UtcNow,
                Kind = (string?)m.Attribute("kind") ?? "Text",
                Text = (string?)m.Element("Text") ?? "",
                Context = MapContext(m.Element("Context"))
            }).ToList()
        }).Where(x => !string.IsNullOrWhiteSpace(x.Id)).ToList() ?? [];

        if (items.Count > 0) db.SupportConversations.InsertMany(items);
    }

    private void SeedAdvertisements()
    {
        if (db.Advertisements.CountDocuments(FilterDefinition<AdvertisementDocument>.Empty) > 0) return;
        var path = DataPath("QuangCao.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("QuangCao").Select(e => new AdvertisementDocument
        {
            MaQC = (string?)e.Element("MaQC") ?? Guid.NewGuid().ToString("N"),
            TieuDe = (string?)e.Element("TieuDe") ?? "",
            MoTa = (string?)e.Element("MoTa") ?? "",
            HinhAnh = (string?)e.Element("HinhAnh") ?? "",
            ThuTu = (int?)e.Element("ThuTu") ?? 1,
            ThoiGianChuyenGiay = (int?)e.Element("ThoiGianChuyenGiay") ?? 6,
            DangHienThi = (bool?)e.Element("DangHienThi") ?? true,
            PromotionCode = (string?)e.Element("PromotionCode") ?? ""
        }).ToList() ?? [];

        if (items.Count > 0)
        {
            db.Advertisements.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} quảng cáo từ QuangCao.xml sang MongoDB.", items.Count);
        }
    }

    private void SeedNews()
    {
        if (db.News.CountDocuments(FilterDefinition<NewsDocument>.Empty) > 0) return;
        var path = DataPath("TinTuc.xml");
        if (!File.Exists(path)) return;

        var doc = XDocument.Load(path);
        var items = doc.Root?.Elements("TinTuc").Select(el => new NewsDocument
        {
            MaTT = el.Element("MaTT")?.Value ?? "",
            TieuDe = el.Element("TieuDe")?.Value ?? "",
            TomTat = el.Element("TomTat")?.Value ?? "",
            NoiDung = el.Element("NoiDung")?.Value ?? "",
            HinhAnh = el.Element("HinhAnh")?.Value ?? "",
            NgayDang = DateTime.TryParse(el.Element("NgayDang")?.Value, out var d) ? d : DateTime.Now,
            DanhMuc = el.Element("DanhMuc")?.Value ?? "Tin công nghệ",
            TacGia = el.Element("TacGia")?.Value ?? "Ban biên tập",
            LienKetGoc = el.Element("LienKetGoc")?.Value ?? "",
            LuotXem = int.TryParse(el.Element("LuotXem")?.Value, out var v) ? v : 0,
            NoiBat = bool.TryParse(el.Element("NoiBat")?.Value, out var nb) && nb
        }).Where(x => !string.IsNullOrWhiteSpace(x.MaTT)).ToList() ?? [];

        if (items.Count > 0)
        {
            db.News.InsertMany(items);
            logger.LogInformation("Đã chuyển {Count} tin tức từ TinTuc.xml sang MongoDB.", items.Count);
        }
    }

    private static SupportContext? MapContext(XElement? x) => x == null ? null : new(
        (string?)x.Attribute("kind") ?? "",
        (string?)x.Attribute("referenceId") ?? "",
        (string?)x.Element("Title") ?? "",
        (string?)x.Element("Image") ?? "",
        (string?)x.Element("Description") ?? "",
        decimal.TryParse((string?)x.Element("Amount"), NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) ? amt : 0,
        (string?)x.Element("Status") ?? "",
        (bool?)x.Element("Available") ?? false,
        DateTimeOffset.TryParse((string?)x.Attribute("at"), out var at) ? at : DateTimeOffset.UtcNow,
        (string?)x.Attribute("by") ?? "");
}
