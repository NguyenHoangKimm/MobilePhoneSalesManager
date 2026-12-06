using System.Globalization;
using System.Xml.Linq;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services
{
    public class TinTucXmlService
    {
        private readonly string _xmlPath;
        private readonly string _xsdPath;
        private readonly XmlValidationService _validationService;

        public TinTucXmlService(IWebHostEnvironment env, XmlValidationService validationService)
            : this(Path.Combine(env.ContentRootPath, "Data"), validationService)
        {
        }

        public TinTucXmlService(string dataDirectory, XmlValidationService validationService)
        {
            _xmlPath = Path.Combine(dataDirectory, "TinTuc.xml");
            _xsdPath = Path.Combine(dataDirectory, "TinTuc.xsd");
            _validationService = validationService;
        }

        public string GetXmlPath() => _xmlPath;
        public string GetXsdPath() => _xsdPath;

        public List<TinTucModel> GetAll()
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return new List<TinTucModel>();
                var doc = XDocument.Load(_xmlPath);
                return doc.Root?.Elements("TinTuc").Select(MapFromXElement).ToList() ?? new List<TinTucModel>();
            }
        }

        public TinTucModel? GetById(string maTT)
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return null;
                var doc = XDocument.Load(_xmlPath);
                var elem = doc.Root?.Elements("TinTuc")
                    .FirstOrDefault(x => string.Equals((string?)x.Element("MaTT"), maTT, StringComparison.OrdinalIgnoreCase));
                return elem != null ? MapFromXElement(elem) : null;
            }
        }

        public List<TinTucModel> GetHotNews(int count = 4)
        {
            return GetAll()
                .Where(x => !string.IsNullOrWhiteSpace(x.HinhAnh))
                .OrderByDescending(x => x.NgayDang)
                .ThenByDescending(x => x.NoiBat)
                .Take(count)
                .ToList();
        }

        public List<TinTucModel> GetLatest(int count = 6)
        {
            return GetAll()
                .OrderByDescending(x => x.NgayDang)
                .Take(count)
                .ToList();
        }

        public List<TinTucModel> SearchAndFilter(string? keyword, string? danhMuc)
        {
            var list = GetAll();

            if (!string.IsNullOrWhiteSpace(danhMuc) && danhMuc != "ALL")
            {
                list = list.Where(x => string.Equals(x.DanhMuc, danhMuc, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim().ToLowerInvariant();
                list = list.Where(x =>
                    x.TieuDe.ToLowerInvariant().Contains(kw) ||
                    x.TomTat.ToLowerInvariant().Contains(kw) ||
                    x.DanhMuc.ToLowerInvariant().Contains(kw)).ToList();
            }

            return list.OrderByDescending(x => x.NgayDang).ToList();
        }

        public TinTucModel Add(TinTucModel item)
        {
            lock (PrivateXmlStore.Gate)
            {
                var doc = LoadOrCreateDocument();
                var root = doc.Root!;
                item.MaTT = GenerateNextId(root);
                item.LuotXem = Math.Max(0, item.LuotXem);
                if (item.NgayDang == default) item.NgayDang = DateTime.Now;

                root.AddFirst(ToXElement(item));
                ValidateAndSave(doc);
                return item;
            }
        }

        public bool Update(TinTucModel item)
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return false;
                var doc = XDocument.Load(_xmlPath);
                var existing = doc.Root?.Elements("TinTuc")
                    .FirstOrDefault(x => string.Equals((string?)x.Element("MaTT"), item.MaTT, StringComparison.OrdinalIgnoreCase));
                if (existing == null) return false;

                var currentViews = int.TryParse(existing.Element("LuotXem")?.Value, out int v) ? v : 0;
                item.MaTT = existing.Element("MaTT")!.Value;
                item.LuotXem = Math.Max(0, currentViews);
                if (item.NgayDang == default) item.NgayDang = DateTime.Now;

                existing.ReplaceWith(ToXElement(item));
                ValidateAndSave(doc);
                return true;
            }
        }

        public bool SetFeatured(string maTT, bool featured)
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return false;
                var doc = XDocument.Load(_xmlPath);
                var existing = doc.Root?.Elements("TinTuc")
                    .FirstOrDefault(x => string.Equals((string?)x.Element("MaTT"), maTT, StringComparison.OrdinalIgnoreCase));
                if (existing == null) return false;

                existing.SetElementValue("NoiBat", featured ? "true" : "false");
                ValidateAndSave(doc);
                return true;
            }
        }

        public bool Delete(string maTT)
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return false;
                var doc = XDocument.Load(_xmlPath);
                var existing = doc.Root?.Elements("TinTuc")
                    .FirstOrDefault(x => string.Equals((string?)x.Element("MaTT"), maTT, StringComparison.OrdinalIgnoreCase));
                if (existing == null) return false;

                existing.Remove();
                ValidateAndSave(doc);
                return true;
            }
        }

        public void IncrementViews(string maTT)
        {
            lock (PrivateXmlStore.Gate)
            {
                if (!File.Exists(_xmlPath)) return;
                var doc = XDocument.Load(_xmlPath);
                var elem = doc.Root?.Elements("TinTuc")
                    .FirstOrDefault(x => string.Equals((string?)x.Element("MaTT"), maTT, StringComparison.OrdinalIgnoreCase));
                if (elem != null)
                {
                    var viewsElem = elem.Element("LuotXem");
                    int views = int.TryParse(viewsElem?.Value, out int v) ? v : 0;
                    if (viewsElem != null)
                    {
                        viewsElem.Value = (views + 1).ToString();
                        PrivateXmlStore.Save(doc, _xmlPath);
                    }
                }
            }
        }

        private XDocument LoadOrCreateDocument()
        {
            if (File.Exists(_xmlPath)) return XDocument.Load(_xmlPath);
            return new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("DanhSachTinTuc"));
        }

        private static string GenerateNextId(XElement root)
        {
            int max = 0;
            foreach (var elem in root.Elements("TinTuc"))
            {
                var id = (string?)elem.Element("MaTT") ?? "";
                if (id.StartsWith("TT", StringComparison.OrdinalIgnoreCase) && int.TryParse(id[2..], out int num) && num > max)
                {
                    max = num;
                }
            }
            return $"TT{(max + 1):D3}";
        }

        private static XElement ToXElement(TinTucModel item)
        {
            var el = new XElement("TinTuc",
                new XElement("MaTT", item.MaTT),
                new XElement("TieuDe", item.TieuDe.Trim()),
                new XElement("TomTat", item.TomTat.Trim()),
                new XElement("NoiDung", item.NoiDung.Trim()),
                new XElement("HinhAnh", item.HinhAnh.Trim()),
                new XElement("NgayDang", item.NgayDang.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                new XElement("DanhMuc", item.DanhMuc.Trim()),
                new XElement("TacGia", item.TacGia.Trim()));

            if (!string.IsNullOrWhiteSpace(item.LienKetGoc))
            {
                el.Add(new XElement("LienKetGoc", item.LienKetGoc.Trim()));
            }

            el.Add(
                new XElement("LuotXem", Math.Max(0, item.LuotXem)),
                new XElement("NoiBat", item.NoiBat ? "true" : "false"));

            return el;
        }

        private void ValidateAndSave(XDocument doc)
        {
            if (File.Exists(_xsdPath))
            {
                var validation = _validationService.ValidateXmlContent(doc.ToString(), _xsdPath);
                if (!validation.IsValid)
                {
                    var detail = string.Join("; ", validation.Errors.Select(e => e.Message));
                    throw new InvalidOperationException($"Dữ liệu TinTuc.xml không hợp lệ theo XSD: {detail}");
                }
            }
            PrivateXmlStore.Save(doc, _xmlPath);
        }

        private static TinTucModel MapFromXElement(XElement el)
        {
            return new TinTucModel
            {
                MaTT = el.Element("MaTT")?.Value ?? "",
                TieuDe = el.Element("TieuDe")?.Value ?? "",
                TomTat = el.Element("TomTat")?.Value ?? "",
                NoiDung = el.Element("NoiDung")?.Value ?? "",
                HinhAnh = el.Element("HinhAnh")?.Value ?? "",
                NgayDang = DateTime.TryParse(el.Element("NgayDang")?.Value, out DateTime d) ? d : DateTime.Now,
                DanhMuc = el.Element("DanhMuc")?.Value ?? "Tin công nghệ",
                TacGia = el.Element("TacGia")?.Value ?? "Ban biên tập",
                LienKetGoc = el.Element("LienKetGoc")?.Value ?? "",
                LuotXem = int.TryParse(el.Element("LuotXem")?.Value, out int v) ? v : 0,
                NoiBat = bool.TryParse(el.Element("NoiBat")?.Value, out bool nb) && nb
            };
        }
    }
}
