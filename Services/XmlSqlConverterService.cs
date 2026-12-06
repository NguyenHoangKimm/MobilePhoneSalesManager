using System.Globalization;
using System.Text;
using System.Xml.Linq;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed record XmlToSqlResult(
    bool Success,
    string DatasetKey,
    string DatasetName,
    string SqlScript,
    int RecordCount,
    ValidationResultModel Validation,
    string Message);

public sealed record SqlToXmlResult(
    bool Success,
    string DatasetKey,
    string DatasetName,
    string XmlContent,
    int RecordCount,
    ValidationResultModel Validation,
    string Message);

public sealed class XmlSqlConverterService
{
    private readonly string _dataDir;
    private readonly XmlValidationService _validation;

    public XmlSqlConverterService(IWebHostEnvironment env, XmlValidationService validation)
        : this(Path.Combine(env.ContentRootPath, "Data"), validation)
    {
    }

    public XmlSqlConverterService(string dataDirectory, XmlValidationService validation)
    {
        _dataDir = dataDirectory;
        _validation = validation;
    }

    public static IReadOnlyList<(string Key, string Name, string XmlFile, string XsdFile, string Tables)> Datasets =>
    [
        ("products", "Danh mục sản phẩm", "DienThoai.xml", "DienThoai.xsd", "dbo.DienThoai"),
        ("invoices", "Hóa đơn & Chi tiết (1-N)", "HoaDon.xml", "HoaDon.xsd", "dbo.HoaDon + dbo.ChiTietHoaDon"),
        ("news", "Tin tức công nghệ", "TinTuc.xml", "TinTuc.xsd", "dbo.TinTuc")
    ];

    public XmlToSqlResult ExportXmlToSql(string datasetKey)
    {
        var meta = ResolveDataset(datasetKey);
        if (meta == null)
        {
            return new(false, datasetKey, datasetKey, "", 0, new ValidationResultModel { IsValid = false }, "Bộ dữ liệu không hợp lệ.");
        }

        var xmlPath = Path.Combine(_dataDir, meta.Value.XmlFile);
        var xsdPath = Path.Combine(_dataDir, meta.Value.XsdFile);

        lock (PrivateXmlStore.Gate)
        {
            var validation = _validation.ValidateXml(xmlPath, xsdPath);
            if (!File.Exists(xmlPath))
            {
                return new(false, meta.Value.Key, meta.Value.Name, "", 0, validation, $"Không tìm thấy tệp {meta.Value.XmlFile}.");
            }

            var doc = XDocument.Load(xmlPath);
            var (sql, count) = meta.Value.Key switch
            {
                "products" => BuildProductsSql(doc),
                "invoices" => BuildInvoicesSql(doc),
                "news" => BuildNewsSql(doc),
                _ => ("", 0)
            };

            return new(true, meta.Value.Key, meta.Value.Name, sql, count, validation,
                $"Đã chuyển đổi {count} bản ghi từ {meta.Value.XmlFile} sang T-SQL (SQL Server).");
        }
    }

    public SqlToXmlResult ConvertSqlToXml(string datasetKey, string sqlScript)
    {
        var meta = ResolveDataset(datasetKey);
        if (meta == null)
        {
            return new(false, datasetKey, datasetKey, "", 0, new ValidationResultModel { IsValid = false }, "Bộ dữ liệu không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(sqlScript))
        {
            return new(false, meta.Value.Key, meta.Value.Name, "", 0, new ValidationResultModel { IsValid = false }, "Vui lòng nhập hoặc tải lên nội dung script T-SQL.");
        }

        var xsdPath = Path.Combine(_dataDir, meta.Value.XsdFile);
        var inserts = ParseInsertStatements(sqlScript);

        XDocument doc;
        int count;
        try
        {
            (doc, count) = meta.Value.Key switch
            {
                "products" => BuildProductsXml(inserts),
                "invoices" => BuildInvoicesXml(inserts),
                "news" => BuildNewsXml(inserts),
                _ => (new XDocument(), 0)
            };
        }
        catch (Exception ex)
        {
            return new(false, meta.Value.Key, meta.Value.Name, "", 0, new ValidationResultModel { IsValid = false },
                $"Lỗi phân tích câu lệnh SQL: {ex.Message}");
        }

        if (count == 0)
        {
            return new(false, meta.Value.Key, meta.Value.Name, "", 0, new ValidationResultModel { IsValid = false },
                $"Không tìm thấy câu lệnh INSERT INTO phù hợp cho bảng {meta.Value.Tables}.");
        }

        var xmlText = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + doc.ToString();
        var validation = _validation.ValidateXmlContent(xmlText, xsdPath);
        var msg = validation.IsValid
            ? $"Chuyển đổi thành công {count} bản ghi sang XML và đạt chuẩn {meta.Value.XsdFile}."
            : $"Đã tạo XML ({count} bản ghi) nhưng có {validation.Errors.Count} lỗi vi phạm {meta.Value.XsdFile}.";

        return new(validation.IsValid, meta.Value.Key, meta.Value.Name, xmlText, count, validation, msg);
    }

    public (bool Success, string Message) ApplyXmlToDataset(string datasetKey, string xmlContent)
    {
        var meta = ResolveDataset(datasetKey);
        if (meta == null) return (false, "Bộ dữ liệu không hợp lệ.");

        var xmlPath = Path.Combine(_dataDir, meta.Value.XmlFile);
        var xsdPath = Path.Combine(_dataDir, meta.Value.XsdFile);

        var validation = _validation.ValidateXmlContent(xmlContent, xsdPath);
        if (!validation.IsValid)
        {
            return (false, $"Từ chối lưu: XML không đạt chuẩn {meta.Value.XsdFile} ({validation.Errors.FirstOrDefault()?.Message}).");
        }

        lock (PrivateXmlStore.Gate)
        {
            if (File.Exists(xmlPath))
            {
                File.Copy(xmlPath, xmlPath + ".bak", overwrite: true);
            }
            var doc = XDocument.Parse(xmlContent);
            PrivateXmlStore.Save(doc, xmlPath);
        }

        return (true, $"Đã đồng bộ dữ liệu XML vào Data/{meta.Value.XmlFile} (đã tạo bản sao lưu .bak).");
    }

    private static (string Key, string Name, string XmlFile, string XsdFile, string Tables)? ResolveDataset(string key)
    {
        foreach (var item in Datasets)
        {
            if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item;
        }
        return null;
    }

    // ==================== XML -> T-SQL GENERATORS ====================

    private static (string Sql, int Count) BuildProductsSql(XDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("-- =============================================================");
        sb.AppendLine("-- CHUYEN DOI XML -> SQL SERVER (T-SQL) | BANG: dbo.DienThoai");
        sb.AppendLine($"-- Thoi diem tao: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine("-- =============================================================");
        sb.AppendLine("IF OBJECT_ID(N'dbo.DienThoai', N'U') IS NULL");
        sb.AppendLine("BEGIN");
        sb.AppendLine("    CREATE TABLE dbo.DienThoai (");
        sb.AppendLine("        MaSP NVARCHAR(64) PRIMARY KEY,");
        sb.AppendLine("        TenSP NVARCHAR(250) NOT NULL,");
        sb.AppendLine("        MaHang NVARCHAR(32) NOT NULL,");
        sb.AppendLine("        TenHang NVARCHAR(100) NOT NULL,");
        sb.AppendLine("        GiaBan DECIMAL(18, 0) NOT NULL,");
        sb.AppendLine("        SoLuongTon INT NOT NULL,");
        sb.AppendLine("        ManHinh NVARCHAR(250) NULL,");
        sb.AppendLine("        RAM NVARCHAR(50) NULL,");
        sb.AppendLine("        BoNhoTrong NVARCHAR(50) NULL,");
        sb.AppendLine("        Pin NVARCHAR(100) NULL,");
        sb.AppendLine("        Chip NVARCHAR(200) NULL,");
        sb.AppendLine("        HinhAnh NVARCHAR(500) NULL,");
        sb.AppendLine("        MoTa NVARCHAR(MAX) NULL");
        sb.AppendLine("    );");
        sb.AppendLine("END;");
        sb.AppendLine("GO");
        sb.AppendLine("DELETE FROM dbo.DienThoai;");
        sb.AppendLine();

        int count = 0;
        foreach (var el in doc.Root?.Elements("DienThoai") ?? Enumerable.Empty<XElement>())
        {
            var ts = el.Element("ThongSoKyThuat");
            sb.Append("INSERT INTO dbo.DienThoai (MaSP, TenSP, MaHang, TenHang, GiaBan, SoLuongTon, ManHinh, RAM, BoNhoTrong, Pin, Chip, HinhAnh, MoTa) VALUES (");
            sb.Append(SqlStr(el.Element("MaSP")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("TenSP")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("MaHang")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("TenHang")?.Value)).Append(", ");
            sb.Append(SqlNum(el.Element("GiaBan")?.Value)).Append(", ");
            sb.Append(SqlInt(el.Element("SoLuongTon")?.Value)).Append(", ");
            sb.Append(SqlStr(ts?.Element("ManHinh")?.Value)).Append(", ");
            sb.Append(SqlStr(ts?.Element("RAM")?.Value)).Append(", ");
            sb.Append(SqlStr(ts?.Element("BoNhoTrong")?.Value)).Append(", ");
            sb.Append(SqlStr(ts?.Element("Pin")?.Value)).Append(", ");
            sb.Append(SqlStr(ts?.Element("Chip")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("HinhAnh")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("MoTa")?.Value)).AppendLine(");");
            count++;
        }

        sb.AppendLine("GO");
        sb.AppendLine();
        sb.AppendLine("-- Mau truy van SQL Server xuat nguoc bang dbo.DienThoai ra XML (FOR XML PATH):");
        sb.AppendLine("/*");
        sb.AppendLine("SELECT");
        sb.AppendLine("    MaSP, TenSP, MaHang, TenHang, GiaBan, SoLuongTon,");
        sb.AppendLine("    ManHinh AS [ThongSoKyThuat/ManHinh],");
        sb.AppendLine("    RAM AS [ThongSoKyThuat/RAM],");
        sb.AppendLine("    BoNhoTrong AS [ThongSoKyThuat/BoNhoTrong],");
        sb.AppendLine("    Pin AS [ThongSoKyThuat/Pin],");
        sb.AppendLine("    Chip AS [ThongSoKyThuat/Chip],");
        sb.AppendLine("    HinhAnh, MoTa");
        sb.AppendLine("FROM dbo.DienThoai");
        sb.AppendLine("FOR XML PATH('DienThoai'), ROOT('DanhSachDienThoai');");
        sb.AppendLine("*/");

        return (sb.ToString(), count);
    }

    private static (string Sql, int Count) BuildInvoicesSql(XDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("-- =============================================================================");
        sb.AppendLine("-- CHUYEN DOI XML -> SQL SERVER (T-SQL) | BANG QUAN HE 1-N: HoaDon & ChiTietHoaDon");
        sb.AppendLine($"-- Thoi diem tao: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine("-- =============================================================================");
        sb.AppendLine("IF OBJECT_ID(N'dbo.HoaDon', N'U') IS NULL");
        sb.AppendLine("BEGIN");
        sb.AppendLine("    CREATE TABLE dbo.HoaDon (");
        sb.AppendLine("        MaHD NVARCHAR(64) PRIMARY KEY,");
        sb.AppendLine("        NgayLap NVARCHAR(40) NOT NULL,");
        sb.AppendLine("        TenKH NVARCHAR(150) NOT NULL,");
        sb.AppendLine("        SoDienThoai NVARCHAR(20) NOT NULL,");
        sb.AppendLine("        DiaChi NVARCHAR(300) NULL,");
        sb.AppendLine("        NhanVien NVARCHAR(150) NULL,");
        sb.AppendLine("        TongTien DECIMAL(18, 0) NOT NULL,");
        sb.AppendLine("        GhiChu NVARCHAR(500) NULL,");
        sb.AppendLine("        PaymentMethod NVARCHAR(40) NULL");
        sb.AppendLine("    );");
        sb.AppendLine("END;");
        sb.AppendLine("IF OBJECT_ID(N'dbo.ChiTietHoaDon', N'U') IS NULL");
        sb.AppendLine("BEGIN");
        sb.AppendLine("    CREATE TABLE dbo.ChiTietHoaDon (");
        sb.AppendLine("        Id INT IDENTITY(1,1) PRIMARY KEY,");
        sb.AppendLine("        MaHD NVARCHAR(64) NOT NULL FOREIGN KEY REFERENCES dbo.HoaDon(MaHD) ON DELETE CASCADE,");
        sb.AppendLine("        MaSP NVARCHAR(64) NOT NULL,");
        sb.AppendLine("        TenSP NVARCHAR(250) NOT NULL,");
        sb.AppendLine("        SoLuong INT NOT NULL,");
        sb.AppendLine("        DonGia DECIMAL(18, 0) NOT NULL,");
        sb.AppendLine("        ThanhTien DECIMAL(18, 0) NOT NULL");
        sb.AppendLine("    );");
        sb.AppendLine("END;");
        sb.AppendLine("GO");
        sb.AppendLine("DELETE FROM dbo.ChiTietHoaDon;");
        sb.AppendLine("DELETE FROM dbo.HoaDon;");
        sb.AppendLine();

        int count = 0;
        foreach (var hd in doc.Root?.Elements("HoaDon") ?? Enumerable.Empty<XElement>())
        {
            var maHd = hd.Element("MaHD")?.Value ?? "";
            var kh = hd.Element("KhachHang");
            sb.Append("INSERT INTO dbo.HoaDon (MaHD, NgayLap, TenKH, SoDienThoai, DiaChi, NhanVien, TongTien, GhiChu, PaymentMethod) VALUES (");
            sb.Append(SqlStr(maHd)).Append(", ");
            sb.Append(SqlStr(hd.Element("NgayLap")?.Value)).Append(", ");
            sb.Append(SqlStr(kh?.Element("TenKH")?.Value)).Append(", ");
            sb.Append(SqlStr(kh?.Element("SoDienThoai")?.Value)).Append(", ");
            sb.Append(SqlStr(kh?.Element("DiaChi")?.Value)).Append(", ");
            sb.Append(SqlStr(hd.Element("NhanVien")?.Value)).Append(", ");
            sb.Append(SqlNum(hd.Element("TongTien")?.Value)).Append(", ");
            sb.Append(SqlStr(hd.Element("GhiChu")?.Value)).Append(", ");
            sb.Append(SqlStr(hd.Element("PaymentMethod")?.Value)).AppendLine(");");

            foreach (var ct in hd.Element("ChiTietHoaDon")?.Elements("ChiTiet") ?? Enumerable.Empty<XElement>())
            {
                sb.Append("INSERT INTO dbo.ChiTietHoaDon (MaHD, MaSP, TenSP, SoLuong, DonGia, ThanhTien) VALUES (");
                sb.Append(SqlStr(maHd)).Append(", ");
                sb.Append(SqlStr(ct.Element("MaSP")?.Value)).Append(", ");
                sb.Append(SqlStr(ct.Element("TenSP")?.Value)).Append(", ");
                sb.Append(SqlInt(ct.Element("SoLuong")?.Value)).Append(", ");
                sb.Append(SqlNum(ct.Element("DonGia")?.Value)).Append(", ");
                sb.Append(SqlNum(ct.Element("ThanhTien")?.Value)).AppendLine(");");
            }
            count++;
        }

        sb.AppendLine("GO");
        sb.AppendLine();
        sb.AppendLine("-- Mau truy van SQL Server xuat nguoc HoaDon + ChiTietHoaDon ra XML long nhau:");
        sb.AppendLine("/*");
        sb.AppendLine("SELECT");
        sb.AppendLine("    h.MaHD, h.NgayLap,");
        sb.AppendLine("    h.TenKH AS [KhachHang/TenKH], h.SoDienThoai AS [KhachHang/SoDienThoai], h.DiaChi AS [KhachHang/DiaChi],");
        sb.AppendLine("    h.NhanVien,");
        sb.AppendLine("    (SELECT c.MaSP, c.TenSP, c.SoLuong, c.DonGia, c.ThanhTien FROM dbo.ChiTietHoaDon c WHERE c.MaHD = h.MaHD FOR XML PATH('ChiTiet'), TYPE) AS ChiTietHoaDon,");
        sb.AppendLine("    h.TongTien, h.GhiChu, h.PaymentMethod");
        sb.AppendLine("FROM dbo.HoaDon h");
        sb.AppendLine("FOR XML PATH('HoaDon'), ROOT('DanhSachHoaDon');");
        sb.AppendLine("*/");

        return (sb.ToString(), count);
    }

    private static (string Sql, int Count) BuildNewsSql(XDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("-- =============================================================");
        sb.AppendLine("-- CHUYEN DOI XML -> SQL SERVER (T-SQL) | BANG: dbo.TinTuc");
        sb.AppendLine($"-- Thoi diem tao: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine("-- =============================================================");
        sb.AppendLine("IF OBJECT_ID(N'dbo.TinTuc', N'U') IS NULL");
        sb.AppendLine("BEGIN");
        sb.AppendLine("    CREATE TABLE dbo.TinTuc (");
        sb.AppendLine("        MaTT NVARCHAR(16) PRIMARY KEY,");
        sb.AppendLine("        TieuDe NVARCHAR(250) NOT NULL,");
        sb.AppendLine("        TomTat NVARCHAR(600) NOT NULL,");
        sb.AppendLine("        NoiDung NVARCHAR(MAX) NOT NULL,");
        sb.AppendLine("        HinhAnh NVARCHAR(500) NOT NULL,");
        sb.AppendLine("        NgayDang NVARCHAR(40) NOT NULL,");
        sb.AppendLine("        DanhMuc NVARCHAR(100) NOT NULL,");
        sb.AppendLine("        TacGia NVARCHAR(120) NOT NULL,");
        sb.AppendLine("        LienKetGoc NVARCHAR(500) NULL,");
        sb.AppendLine("        LuotXem INT NOT NULL,");
        sb.AppendLine("        NoiBat BIT NOT NULL");
        sb.AppendLine("    );");
        sb.AppendLine("END;");
        sb.AppendLine("GO");
        sb.AppendLine("DELETE FROM dbo.TinTuc;");
        sb.AppendLine();

        int count = 0;
        foreach (var el in doc.Root?.Elements("TinTuc") ?? Enumerable.Empty<XElement>())
        {
            bool featured = bool.TryParse(el.Element("NoiBat")?.Value, out var nb) && nb;
            sb.Append("INSERT INTO dbo.TinTuc (MaTT, TieuDe, TomTat, NoiDung, HinhAnh, NgayDang, DanhMuc, TacGia, LienKetGoc, LuotXem, NoiBat) VALUES (");
            sb.Append(SqlStr(el.Element("MaTT")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("TieuDe")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("TomTat")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("NoiDung")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("HinhAnh")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("NgayDang")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("DanhMuc")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("TacGia")?.Value)).Append(", ");
            sb.Append(SqlStr(el.Element("LienKetGoc")?.Value)).Append(", ");
            sb.Append(SqlInt(el.Element("LuotXem")?.Value)).Append(", ");
            sb.Append(featured ? "1" : "0").AppendLine(");");
            count++;
        }

        sb.AppendLine("GO");
        sb.AppendLine();
        sb.AppendLine("-- Mau truy van SQL Server xuat nguoc bang dbo.TinTuc ra XML (FOR XML PATH):");
        sb.AppendLine("/*");
        sb.AppendLine("SELECT MaTT, TieuDe, TomTat, NoiDung, HinhAnh, NgayDang, DanhMuc, TacGia, LienKetGoc, LuotXem,");
        sb.AppendLine("       CASE WHEN NoiBat = 1 THEN 'true' ELSE 'false' END AS NoiBat");
        sb.AppendLine("FROM dbo.TinTuc");
        sb.AppendLine("FOR XML PATH('TinTuc'), ROOT('DanhSachTinTuc');");
        sb.AppendLine("*/");

        return (sb.ToString(), count);
    }

    // ==================== T-SQL -> XML RECONSTRUCTORS ====================

    private static (XDocument Doc, int Count) BuildProductsXml(List<ParsedInsert> inserts)
    {
        var root = new XElement("DanhSachDienThoai");
        int count = 0;

        foreach (var row in inserts.Where(x => x.Table.Equals("DienThoai", StringComparison.OrdinalIgnoreCase)))
        {
            root.Add(new XElement("DienThoai",
                new XElement("MaSP", row.Get("MaSP")),
                new XElement("TenSP", row.Get("TenSP")),
                new XElement("MaHang", row.Get("MaHang")),
                new XElement("TenHang", row.Get("TenHang")),
                new XElement("GiaBan", row.Get("GiaBan", "0")),
                new XElement("SoLuongTon", row.Get("SoLuongTon", "0")),
                new XElement("ThongSoKyThuat",
                    new XElement("ManHinh", row.Get("ManHinh")),
                    new XElement("RAM", row.Get("RAM")),
                    new XElement("BoNhoTrong", row.Get("BoNhoTrong")),
                    new XElement("Pin", row.Get("Pin")),
                    new XElement("Chip", row.Get("Chip"))),
                new XElement("HinhAnh", row.Get("HinhAnh")),
                new XElement("MoTa", row.Get("MoTa"))));
            count++;
        }

        return (new XDocument(root), count);
    }

    private static (XDocument Doc, int Count) BuildInvoicesXml(List<ParsedInsert> inserts)
    {
        var root = new XElement("DanhSachHoaDon");
        var detailsByInvoice = inserts
            .Where(x => x.Table.Equals("ChiTietHoaDon", StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Get("MaHD"), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        int count = 0;
        foreach (var row in inserts.Where(x => x.Table.Equals("HoaDon", StringComparison.OrdinalIgnoreCase)))
        {
            var maHd = row.Get("MaHD");
            var chiTietEl = new XElement("ChiTietHoaDon");
            if (detailsByInvoice.TryGetValue(maHd, out var lines))
            {
                foreach (var line in lines)
                {
                    chiTietEl.Add(new XElement("ChiTiet",
                        new XElement("MaSP", line.Get("MaSP")),
                        new XElement("TenSP", line.Get("TenSP")),
                        new XElement("SoLuong", line.Get("SoLuong", "1")),
                        new XElement("DonGia", line.Get("DonGia", "0")),
                        new XElement("ThanhTien", line.Get("ThanhTien", "0"))));
                }
            }

            var hdEl = new XElement("HoaDon",
                new XElement("MaHD", maHd),
                new XElement("NgayLap", row.Get("NgayLap")),
                new XElement("KhachHang",
                    new XElement("TenKH", row.Get("TenKH")),
                    new XElement("SoDienThoai", row.Get("SoDienThoai")),
                    new XElement("DiaChi", row.Get("DiaChi"))),
                new XElement("NhanVien", row.Get("NhanVien")),
                chiTietEl,
                new XElement("TongTien", row.Get("TongTien", "0")),
                new XElement("GhiChu", row.Get("GhiChu")));

            var pm = row.Get("PaymentMethod");
            if (!string.IsNullOrWhiteSpace(pm))
            {
                hdEl.Add(new XElement("PaymentMethod", pm));
            }

            root.Add(hdEl);
            count++;
        }

        return (new XDocument(root), count);
    }

    private static (XDocument Doc, int Count) BuildNewsXml(List<ParsedInsert> inserts)
    {
        var root = new XElement("DanhSachTinTuc");
        int count = 0;

        foreach (var row in inserts.Where(x => x.Table.Equals("TinTuc", StringComparison.OrdinalIgnoreCase)))
        {
            var rawFeat = row.Get("NoiBat", "0").Trim();
            var isFeatured = rawFeat == "1" || rawFeat.Equals("true", StringComparison.OrdinalIgnoreCase);

            var ttEl = new XElement("TinTuc",
                new XElement("MaTT", row.Get("MaTT")),
                new XElement("TieuDe", row.Get("TieuDe")),
                new XElement("TomTat", row.Get("TomTat")),
                new XElement("NoiDung", row.Get("NoiDung")),
                new XElement("HinhAnh", row.Get("HinhAnh")),
                new XElement("NgayDang", row.Get("NgayDang")),
                new XElement("DanhMuc", row.Get("DanhMuc")),
                new XElement("TacGia", row.Get("TacGia")));

            var link = row.Get("LienKetGoc");
            if (!string.IsNullOrWhiteSpace(link))
            {
                ttEl.Add(new XElement("LienKetGoc", link));
            }

            ttEl.Add(
                new XElement("LuotXem", row.Get("LuotXem", "0")),
                new XElement("NoiBat", isFeatured ? "true" : "false"));

            root.Add(ttEl);
            count++;
        }

        return (new XDocument(root), count);
    }

    // ==================== SAFE SQL LITERAL & INSERT PARSER ====================

    private sealed class ParsedInsert
    {
        public string Table { get; init; } = "";
        public Dictionary<string, string> Columns { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string Get(string col, string fallback = "") => Columns.TryGetValue(col, out var val) ? val : fallback;
    }

    private static List<ParsedInsert> ParseInsertStatements(string sql)
    {
        var result = new List<ParsedInsert>();
        int i = 0, len = sql.Length;

        while (i < len)
        {
            // Skip line comments -- ...
            if (i + 1 < len && sql[i] == '-' && sql[i + 1] == '-')
            {
                while (i < len && sql[i] != '\n') i++;
                continue;
            }
            // Skip block comments /* ... */
            if (i + 1 < len && sql[i] == '/' && sql[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < len && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                i += 2;
                continue;
            }

            // Look for INSERT INTO
            if (MatchKeyword(sql, i, "INSERT"))
            {
                int pos = i + 6;
                SkipWs(sql, ref pos);
                if (!MatchKeyword(sql, pos, "INTO")) { i++; continue; }
                pos += 4;
                SkipWs(sql, ref pos);

                var rawTable = ReadIdentifier(sql, ref pos);
                var tableName = rawTable.Contains('.') ? rawTable[(rawTable.LastIndexOf('.') + 1)..] : rawTable;
                tableName = tableName.Trim('[', ']', '`', '"');
                SkipWs(sql, ref pos);

                if (pos >= len || sql[pos] != '(') { i = pos; continue; }
                pos++; // skip '('
                var cols = new List<string>();
                while (pos < len && sql[pos] != ')')
                {
                    SkipWs(sql, ref pos);
                    var col = ReadIdentifier(sql, ref pos).Trim('[', ']', '`', '"');
                    if (!string.IsNullOrEmpty(col)) cols.Add(col);
                    SkipWs(sql, ref pos);
                    if (pos < len && sql[pos] == ',') pos++;
                }
                if (pos < len && sql[pos] == ')') pos++;
                SkipWs(sql, ref pos);

                if (!MatchKeyword(sql, pos, "VALUES")) { i = pos; continue; }
                pos += 6;
                SkipWs(sql, ref pos);
                if (pos >= len || sql[pos] != '(') { i = pos; continue; }
                pos++; // skip '('

                var vals = new List<string>();
                while (pos < len && sql[pos] != ')')
                {
                    SkipWs(sql, ref pos);
                    vals.Add(ReadSqlValue(sql, ref pos));
                    SkipWs(sql, ref pos);
                    if (pos < len && sql[pos] == ',') pos++;
                }
                if (pos < len && sql[pos] == ')') pos++;

                var parsed = new ParsedInsert { Table = tableName };
                for (int c = 0; c < Math.Min(cols.Count, vals.Count); c++)
                {
                    parsed.Columns[cols[c]] = vals[c];
                }
                result.Add(parsed);
                i = pos;
                continue;
            }

            i++;
        }

        return result;
    }

    private static bool MatchKeyword(string s, int index, string keyword)
    {
        if (index + keyword.Length > s.Length) return false;
        if (!s.AsSpan(index, keyword.Length).Equals(keyword, StringComparison.OrdinalIgnoreCase)) return false;
        if (index > 0 && (char.IsLetterOrDigit(s[index - 1]) || s[index - 1] == '_')) return false;
        int end = index + keyword.Length;
        if (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '_')) return false;
        return true;
    }

    private static void SkipWs(string s, ref int pos)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
    }

    private static string ReadIdentifier(string s, ref int pos)
    {
        int start = pos;
        while (pos < s.Length && (char.IsLetterOrDigit(s[pos]) || s[pos] is '_' or '.' or '[' or ']' or '"' or '`')) pos++;
        return s[start..pos];
    }

    private static string ReadSqlValue(string s, ref int pos)
    {
        if (pos >= s.Length) return "";
        // Unicode string N'...' or standard '...'
        if ((s[pos] == 'N' || s[pos] == 'n') && pos + 1 < s.Length && s[pos + 1] == '\'') pos++;
        if (s[pos] == '\'')
        {
            pos++;
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                if (s[pos] == '\'')
                {
                    if (pos + 1 < s.Length && s[pos + 1] == '\'')
                    {
                        sb.Append('\'');
                        pos += 2;
                        continue;
                    }
                    pos++;
                    break;
                }
                sb.Append(s[pos++]);
            }
            return sb.ToString();
        }

        int start = pos;
        while (pos < s.Length && s[pos] != ',' && s[pos] != ')') pos++;
        var token = s[start..pos].Trim();
        return token.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? "" : token;
    }

    private static string SqlStr(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "N''";
        return "N'" + value.Replace("'", "''") + "'";
    }

    private static string SqlNum(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)
            ? n.ToString(CultureInfo.InvariantCulture)
            : "0";

    private static string SqlInt(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n.ToString(CultureInfo.InvariantCulture)
            : "0";
}
