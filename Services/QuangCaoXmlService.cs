using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public class QuangCaoXmlService(MongoDbContext db)
{
    public List<QuangCaoModel> GetAll()
    {
        return db.Advertisements.Find(FilterDefinition<AdvertisementDocument>.Empty)
            .ToList()
            .Select(MapToModel)
            .OrderBy(x => x.ThuTu)
            .ToList();
    }

    public List<QuangCaoModel> GetActive() => GetAll().Where(x => x.DangHienThi).ToList();

    public void Add(QuangCaoModel ad)
    {
        ad.MaQC = Guid.NewGuid().ToString("N");
        db.Advertisements.InsertOne(MapToDocument(ad));
    }

    public bool Update(QuangCaoModel ad)
    {
        var result = db.Advertisements.ReplaceOne(x => x.MaQC == ad.MaQC, MapToDocument(ad));
        return result.MatchedCount > 0;
    }

    public bool SetVisibility(string id, bool enabled)
    {
        var result = db.Advertisements.UpdateOne(x => x.MaQC == id, Builders<AdvertisementDocument>.Update.Set(x => x.DangHienThi, enabled));
        return result.MatchedCount > 0;
    }

    public bool Delete(string id)
    {
        var result = db.Advertisements.DeleteOne(x => x.MaQC == id);
        return result.DeletedCount > 0;
    }

    private static QuangCaoModel MapToModel(AdvertisementDocument doc) => new()
    {
        MaQC = doc.MaQC,
        TieuDe = doc.TieuDe,
        MoTa = doc.MoTa,
        HinhAnh = doc.HinhAnh,
        ThuTu = doc.ThuTu,
        ThoiGianChuyenGiay = doc.ThoiGianChuyenGiay,
        DangHienThi = doc.DangHienThi,
        PromotionCode = doc.PromotionCode
    };

    private static AdvertisementDocument MapToDocument(QuangCaoModel ad) => new()
    {
        MaQC = ad.MaQC,
        TieuDe = ad.TieuDe,
        MoTa = ad.MoTa,
        HinhAnh = ad.HinhAnh,
        ThuTu = ad.ThuTu,
        ThoiGianChuyenGiay = ad.ThoiGianChuyenGiay,
        DangHienThi = ad.DangHienThi,
        PromotionCode = ad.PromotionCode ?? ""
    };
}
