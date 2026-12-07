using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services
{
    public class TinTucXmlService
    {
        private readonly string _xmlPath;
        private readonly string _xsdPath;
        private readonly MongoDbContext _db;

        public TinTucXmlService(IWebHostEnvironment env, MongoDbContext db)
        {
            _xmlPath = Path.Combine(env.ContentRootPath, "Data", "TinTuc.xml");
            _xsdPath = Path.Combine(env.ContentRootPath, "Data", "TinTuc.xsd");
            _db = db;
        }

        public string GetXmlPath() => _xmlPath;
        public string GetXsdPath() => _xsdPath;

        public List<TinTucModel> GetAll()
        {
            return _db.News.Find(FilterDefinition<NewsDocument>.Empty)
                .ToList()
                .Select(MapToModel)
                .ToList();
        }

        public TinTucModel? GetById(string maTT)
        {
            if (string.IsNullOrWhiteSpace(maTT)) return null;
            var doc = _db.News.Find(FilterDefinition<NewsDocument>.Empty)
                .ToList()
                .FirstOrDefault(x => string.Equals(x.MaTT, maTT, StringComparison.OrdinalIgnoreCase));
            return doc != null ? MapToModel(doc) : null;
        }

        public List<TinTucModel> GetHotNews(int count = 4) => GetAll()
            .Where(x => !string.IsNullOrWhiteSpace(x.HinhAnh))
            .OrderByDescending(x => x.NgayDang)
            .ThenByDescending(x => x.NoiBat)
            .Take(count)
            .ToList();

        public List<TinTucModel> GetLatest(int count = 6) => GetAll()
            .OrderByDescending(x => x.NgayDang)
            .Take(count)
            .ToList();

        public List<TinTucModel> SearchAndFilter(string? keyword, string? danhMuc)
        {
            var list = GetAll();
            if (!string.IsNullOrWhiteSpace(danhMuc) && danhMuc != "ALL")
                list = list.Where(x => string.Equals(x.DanhMuc, danhMuc, StringComparison.OrdinalIgnoreCase)).ToList();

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
                var all = _db.News.Find(FilterDefinition<NewsDocument>.Empty).ToList();
                int max = 0;
                foreach (var n in all)
                {
                    if (n.MaTT.StartsWith("TT", StringComparison.OrdinalIgnoreCase) && int.TryParse(n.MaTT[2..], out int num) && num > max)
                        max = num;
                }
                item.MaTT = $"TT{(max + 1):D3}";
                item.LuotXem = Math.Max(0, item.LuotXem);
                if (item.NgayDang == default) item.NgayDang = DateTime.Now;

                _db.News.InsertOne(MapToDocument(item));
                return item;
            }
        }

        public bool Update(TinTucModel item)
        {
            lock (PrivateXmlStore.Gate)
            {
                var existing = GetById(item.MaTT);
                if (existing == null) return false;
                item.MaTT = existing.MaTT;
                item.LuotXem = Math.Max(0, existing.LuotXem);
                if (item.NgayDang == default) item.NgayDang = DateTime.Now;
                _db.News.ReplaceOne(x => x.MaTT == existing.MaTT, MapToDocument(item));
                return true;
            }
        }

        public bool SetFeatured(string maTT, bool featured)
        {
            var existing = GetById(maTT);
            if (existing == null) return false;
            var result = _db.News.UpdateOne(x => x.MaTT == existing.MaTT, Builders<NewsDocument>.Update.Set(x => x.NoiBat, featured));
            return result.MatchedCount > 0;
        }

        public bool Delete(string maTT)
        {
            var existing = GetById(maTT);
            if (existing == null) return false;
            var result = _db.News.DeleteOne(x => x.MaTT == existing.MaTT);
            return result.DeletedCount > 0;
        }

        public void IncrementViews(string maTT)
        {
            var existing = GetById(maTT);
            if (existing == null) return;
            _db.News.UpdateOne(x => x.MaTT == existing.MaTT, Builders<NewsDocument>.Update.Inc(x => x.LuotXem, 1));
        }

        private static TinTucModel MapToModel(NewsDocument doc) => new()
        {
            MaTT = doc.MaTT,
            TieuDe = doc.TieuDe,
            TomTat = doc.TomTat,
            NoiDung = doc.NoiDung,
            HinhAnh = doc.HinhAnh,
            NgayDang = doc.NgayDang,
            DanhMuc = doc.DanhMuc,
            TacGia = doc.TacGia,
            LienKetGoc = doc.LienKetGoc,
            LuotXem = doc.LuotXem,
            NoiBat = doc.NoiBat
        };

        private static NewsDocument MapToDocument(TinTucModel item) => new()
        {
            MaTT = item.MaTT,
            TieuDe = item.TieuDe.Trim(),
            TomTat = item.TomTat.Trim(),
            NoiDung = item.NoiDung.Trim(),
            HinhAnh = item.HinhAnh.Trim(),
            NgayDang = item.NgayDang,
            DanhMuc = item.DanhMuc.Trim(),
            TacGia = item.TacGia.Trim(),
            LienKetGoc = item.LienKetGoc?.Trim() ?? "",
            LuotXem = Math.Max(0, item.LuotXem),
            NoiBat = item.NoiBat
        };
    }
}
