using System.Globalization;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public class PhoneDetailXmlService(MongoDbContext db)
{
    public Dictionary<string, string> GetModelSeriesMap()
    {
        return db.PhoneDetails.Find(FilterDefinition<PhoneDetailDocument>.Empty)
            .ToList()
            .ToDictionary(x => x.ProductId, x => x.ModelSeries ?? string.Empty, StringComparer.OrdinalIgnoreCase);
    }

    public PhoneDetailMetadata? GetProductMetadata(string productId)
    {
        if (string.IsNullOrWhiteSpace(productId)) return null;
        var all = db.PhoneDetails.Find(FilterDefinition<PhoneDetailDocument>.Empty).ToList();
        var doc = all.FirstOrDefault(x => string.Equals(x.ProductId, productId, StringComparison.OrdinalIgnoreCase));
        return doc == null ? null : MapMetadata(doc);
    }

    public List<PhoneDetailMetadata> GetVariants(string productId)
    {
        var all = db.PhoneDetails.Find(FilterDefinition<PhoneDetailDocument>.Empty).ToList();
        var product = all.FirstOrDefault(x => string.Equals(x.ProductId, productId, StringComparison.OrdinalIgnoreCase));
        if (product == null) return [];

        return all
            .Where(x => string.Equals(x.ModelSeries, product.ModelSeries, StringComparison.OrdinalIgnoreCase))
            .Select(MapMetadata)
            .OrderBy(x => x.ConditionType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ColorName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Sku, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public List<ProductReviewModel> GetReviews(string productId)
    {
        return db.ProductReviews.Find(x => x.ProductId == productId)
            .SortByDescending(x => x.CreatedAt)
            .ToList()
            .Select(x => new ProductReviewModel
            {
                ProductId = x.ProductId,
                AccountId = x.AccountId,
                OrderId = x.OrderId,
                CustomerName = x.CustomerName,
                Rating = x.Rating,
                Content = x.Content,
                CreatedAt = x.CreatedAt
            })
            .ToList();
    }

    public void AddReview(ProductReviewModel review)
    {
        db.ProductReviews.InsertOne(new ProductReviewDocument
        {
            Id = Guid.NewGuid().ToString("N"),
            ProductId = review.ProductId,
            AccountId = review.AccountId,
            OrderId = review.OrderId,
            CustomerName = review.CustomerName,
            Rating = review.Rating,
            Content = review.Content,
            CreatedAt = review.CreatedAt == default ? DateTime.UtcNow : review.CreatedAt
        });
    }

    public (bool Success, string Message) SaveVariant(DienThoaiModel phone, AdminVariantInput input)
    {
        lock (PrivateXmlStore.Gate)
        {
            var categoryId = phone.MaHang == "APPLE" ? "CAT-IPHONE" : "CAT-" + phone.MaHang;
            var existing = db.PhoneDetails.Find(x => x.ProductId == phone.MaSP).FirstOrDefault();
            var image = string.IsNullOrWhiteSpace(input.ImageUrl) ? phone.HinhAnh : input.ImageUrl.Trim();
            var gallery = existing?.Gallery ?? [];
            if (gallery.Count == 0 && !string.IsNullOrWhiteSpace(image)) gallery.Add(image);

            var doc = new PhoneDetailDocument
            {
                ProductId = phone.MaSP,
                CategoryId = categoryId,
                Name = phone.TenSP,
                Brand = phone.TenHang,
                ModelSeries = input.ModelSeries.Trim(),
                ConditionType = input.ConditionType,
                ConditionGrade = input.ConditionGrade.Trim(),
                ConditionDescription = input.ConditionDescription ?? "",
                WarrantyMonths = input.WarrantyMonths,
                ColorName = input.ColorName.Trim(),
                ColorCode = input.ColorCode,
                Image = image,
                Gallery = gallery,
                OriginalPrice = input.OriginalPrice,
                SellingPrice = phone.GiaBan,
                StockQuantity = phone.SoLuongTon,
                Sku = string.IsNullOrWhiteSpace(input.Sku) ? phone.MaSP : input.Sku.Trim(),
                IsFeatured = existing?.IsFeatured ?? false,
                ScreenSize = phone.ThongSo.ManHinh,
                Resolution = input.Resolution ?? "",
                RAM = phone.ThongSo.RAM,
                Storage = input.StorageGB.ToString(CultureInfo.InvariantCulture),
                Battery = phone.ThongSo.Pin,
                Camera = input.Camera ?? "",
                ChargingTechnology = input.ChargingTechnology ?? "",
                Ports = input.Ports ?? "",
                Weight = input.Weight ?? ""
            };

            db.PhoneDetails.ReplaceOne(x => x.ProductId == phone.MaSP, doc, new ReplaceOptions { IsUpsert = true });
            return (true, "Đã cập nhật phiên bản, màu sắc, dung lượng và bảo hành (MongoDB).");
        }
    }

    private static PhoneDetailMetadata MapMetadata(PhoneDetailDocument doc) => new()
    {
        ProductId = doc.ProductId,
        ModelSeries = doc.ModelSeries,
        ConditionType = doc.ConditionType,
        ConditionGrade = doc.ConditionGrade,
        ConditionDescription = doc.ConditionDescription,
        WarrantyMonths = doc.WarrantyMonths,
        ColorName = LocalizeColor(doc.ColorName),
        ColorCode = doc.ColorCode,
        Image = doc.Image,
        OriginalPrice = doc.OriginalPrice,
        Sku = doc.Sku,
        ScreenSize = doc.ScreenSize,
        Resolution = doc.Resolution,
        RAM = doc.RAM,
        Storage = doc.Storage,
        Battery = doc.Battery,
        Camera = doc.Camera,
        ChargingTechnology = doc.ChargingTechnology,
        Ports = doc.Ports,
        Weight = doc.Weight
    };

    private static string LocalizeColor(string color) => color switch
    {
        "Natural Titanium" => "Titan tự nhiên",
        "Blue Titanium" => "Titan xanh",
        "Deep Purple" => "Tím đậm",
        "Titanium Gray" => "Xám Titan",
        "Black Leather" => "Đen",
        "Sepia Brown" => "Nâu",
        "Bay Blue" => "Xanh biển",
        "Phantom Black" => "Đen Phantom",
        _ => color
    };
}
