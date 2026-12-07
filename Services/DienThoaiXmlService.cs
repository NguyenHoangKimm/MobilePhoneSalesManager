using System.Text.RegularExpressions;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services
{
    public class DienThoaiXmlService
    {
        private readonly string _xmlPath;
        private readonly string _xsdPath;
        private readonly MongoDbContext _db;

        public DienThoaiXmlService(IWebHostEnvironment env, MongoDbContext db)
        {
            _xmlPath = Path.Combine(env.ContentRootPath, "Data", "DienThoai.xml");
            _xsdPath = Path.Combine(env.ContentRootPath, "Data", "DienThoai.xsd");
            _db = db;
        }

        public string GetXmlPath() => _xmlPath;
        public string GetXsdPath() => _xsdPath;

        public List<DienThoaiModel> GetAll()
        {
            return _db.Products.Find(FilterDefinition<ProductDocument>.Empty)
                .ToList()
                .Select(MapToModel)
                .ToList();
        }

        public DienThoaiModel? GetById(string maSp)
        {
            if (string.IsNullOrWhiteSpace(maSp)) return null;
            var regex = new MongoDB.Bson.BsonRegularExpression($"^{Regex.Escape(maSp.Trim())}$", "i");
            var doc = _db.Products.Find(Builders<ProductDocument>.Filter.Regex(x => x.MaSP, regex)).FirstOrDefault();
            return doc != null ? MapToModel(doc) : null;
        }

        public List<DienThoaiModel> SearchAndFilter(string keyword, string maHang, decimal? minGia, decimal? maxGia)
        {
            var filters = new List<FilterDefinition<ProductDocument>>();

            if (!string.IsNullOrWhiteSpace(maHang) && maHang != "ALL")
            {
                if (!Regex.IsMatch(maHang, "^[a-zA-Z0-9_-]{1,30}$")) return new List<DienThoaiModel>();
                var brandRegex = new MongoDB.Bson.BsonRegularExpression($"^{Regex.Escape(maHang.Trim())}$", "i");
                filters.Add(Builders<ProductDocument>.Filter.Regex(x => x.MaHang, brandRegex));
            }

            if (minGia.HasValue)
            {
                filters.Add(Builders<ProductDocument>.Filter.Gte(x => x.GiaBan, minGia.Value));
            }

            if (maxGia.HasValue)
            {
                filters.Add(Builders<ProductDocument>.Filter.Lte(x => x.GiaBan, maxGia.Value));
            }

            var combinedFilter = filters.Count > 0
                ? Builders<ProductDocument>.Filter.And(filters)
                : FilterDefinition<ProductDocument>.Empty;

            IEnumerable<DienThoaiModel> items = _db.Products.Find(combinedFilter).ToList().Select(MapToModel);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim().ToLowerInvariant();
                items = items.Where(x =>
                    x.TenSP.ToLowerInvariant().Contains(kw) ||
                    x.MaSP.ToLowerInvariant().Contains(kw) ||
                    x.TenHang.ToLowerInvariant().Contains(kw) ||
                    x.MoTa.ToLowerInvariant().Contains(kw));
            }

            return items.ToList();
        }

        public (bool Success, string Message, ValidationResultModel? Validation) Add(DienThoaiModel model)
        {
            lock (PrivateXmlStore.Gate)
            {
                var existingAll = _db.Products.Find(FilterDefinition<ProductDocument>.Empty).ToList();

                if (string.IsNullOrWhiteSpace(model.MaSP))
                {
                    int maxId = 0;
                    foreach (var el in existingAll)
                    {
                        if (el.MaSP.StartsWith("SP", StringComparison.OrdinalIgnoreCase) && int.TryParse(el.MaSP[2..], out int idVal) && idVal > maxId)
                            maxId = idVal;
                    }
                    model.MaSP = $"SP{(maxId + 1):D3}";
                }

                if (existingAll.Any(x => string.Equals(x.MaSP, model.MaSP, StringComparison.OrdinalIgnoreCase)))
                {
                    return (false, $"Mã sản phẩm '{model.MaSP}' đã tồn tại.", null);
                }

                if (model.GiaBan < 0 || model.SoLuongTon < 0)
                {
                    return (false, "Giá bán và số lượng tồn kho không được âm.", null);
                }

                _db.Products.InsertOne(MapToDocument(model));
                return (true, "Thêm sản phẩm điện thoại mới thành công (MongoDB)!", new ValidationResultModel { IsValid = true });
            }
        }

        public (bool Success, string Message, ValidationResultModel? Validation) Update(DienThoaiModel model)
        {
            lock (PrivateXmlStore.Gate)
            {
                var registered = (int)_db.StockUnits.CountDocuments(x => x.ProductId == model.MaSP && x.Status == "Available");
                if (model.SoLuongTon < registered)
                    return (false, $"Có {registered} máy đã gắn IMEI/serial còn trong kho. Không thể đặt tồn kho thấp hơn số máy này.", null);

                var existing = GetById(model.MaSP);
                if (existing == null)
                    return (false, $"Không tìm thấy sản phẩm có mã '{model.MaSP}'.", null);

                model.MaSP = existing.MaSP;
                _db.Products.ReplaceOne(x => x.MaSP == existing.MaSP, MapToDocument(model));
                return (true, "Cập nhật sản phẩm điện thoại thành công (MongoDB)!", new ValidationResultModel { IsValid = true });
            }
        }

        public bool Delete(string maSp)
        {
            lock (PrivateXmlStore.Gate)
            {
                var activeUnits = _db.StockUnits.Find(x => x.ProductId == maSp && (x.Status == "Available" || x.Status == "Reserved")).Any();
                if (activeUnits) return false;

                var result = _db.Products.DeleteOne(x => x.MaSP == maSp);
                return result.DeletedCount > 0;
            }
        }

        public bool UpdateStock(string maSp, int quantitySold)
        {
            lock (PrivateXmlStore.Gate)
            {
                var product = _db.Products.Find(x => x.MaSP == maSp).FirstOrDefault();
                if (product == null || quantitySold < 0 || product.SoLuongTon < quantitySold) return false;

                var newStock = product.SoLuongTon - quantitySold;
                _db.Products.UpdateOne(x => x.MaSP == maSp, Builders<ProductDocument>.Update.Set(x => x.SoLuongTon, newStock));
                return true;
            }
        }

        public (bool Success, int NewStock, string Message) Restock(string maSp, int quantityToAdd)
        {
            if (quantityToAdd < 1 || quantityToAdd > 1000)
                return (false, 0, "Số lượng nhập thêm phải từ 1 đến 1.000 máy.");

            lock (PrivateXmlStore.Gate)
            {
                var existing = GetById(maSp);
                if (existing == null) return (false, 0, $"Không tìm thấy sản phẩm mã {maSp}.");

                int newStock = existing.SoLuongTon + quantityToAdd;
                _db.Products.UpdateOne(x => x.MaSP == existing.MaSP, Builders<ProductDocument>.Update.Set(x => x.SoLuongTon, newStock));
                _db.PhoneDetails.UpdateOne(x => x.ProductId == existing.MaSP, Builders<PhoneDetailDocument>.Update.Set(x => x.StockQuantity, newStock));

                return (true, newStock, $"Đã nhập thêm {quantityToAdd} máy cho {existing.MaSP} (tồn hiện tại: {newStock} máy).");
            }
        }

        public static DienThoaiModel MapToModel(ProductDocument doc) => new()
        {
            MaSP = doc.MaSP,
            TenSP = doc.TenSP,
            MaHang = doc.MaHang,
            TenHang = doc.TenHang,
            GiaBan = doc.GiaBan,
            SoLuongTon = doc.SoLuongTon,
            ThongSo = doc.ThongSo ?? new ThongSoKyThuatModel(),
            HinhAnh = doc.HinhAnh,
            MoTa = doc.MoTa
        };

        private static ProductDocument MapToDocument(DienThoaiModel m) => new()
        {
            MaSP = m.MaSP,
            TenSP = m.TenSP,
            MaHang = m.MaHang,
            TenHang = m.TenHang,
            GiaBan = m.GiaBan,
            SoLuongTon = m.SoLuongTon,
            ThongSo = m.ThongSo ?? new ThongSoKyThuatModel(),
            HinhAnh = m.HinhAnh,
            MoTa = m.MoTa
        };
    }
}
