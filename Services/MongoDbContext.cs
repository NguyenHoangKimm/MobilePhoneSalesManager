using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class MongoDbSettings
{
    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "MobilePhoneSalesManager";
}

public sealed class PaymentSettings
{
    public string WebhookSecret { get; set; } = "MPM-WEBHOOK-SECRET-2026";
    public string BankCode { get; set; } = "MB";
    public string BankAccount { get; set; } = "0987654321";
    public string BankAccountName { get; set; } = "MOBILE PHONE SALES MANAGER";
    public int ExpiryMinutes { get; set; } = 30;
}

public sealed class MongoDbContext
{
    private static bool _serializersRegistered;
    private static readonly object SerializerGate = new();

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }
    public string DatabaseName { get; }
    public string ConnectionString { get; }

    static MongoDbContext()
    {
        EnsureSerializers();
    }

    private static void EnsureSerializers()
    {
        if (_serializersRegistered) return;
        lock (SerializerGate)
        {
            if (_serializersRegistered) return;
            try
            {
                BsonSerializer.RegisterSerializer(new DecimalSerializer(BsonType.Decimal128));
                BsonSerializer.RegisterSerializer(new NullableSerializer<decimal>(new DecimalSerializer(BsonType.Decimal128)));
                BsonSerializer.RegisterSerializer(new DateTimeOffsetSerializer(BsonType.String));
            }
            catch (BsonSerializationException)
            {
                // Already registered
            }
            _serializersRegistered = true;
        }
    }

    public MongoDbContext(IConfiguration configuration)
    {
        EnsureSerializers();
        var settings = configuration.GetSection("MongoDbSettings").Get<MongoDbSettings>() ?? new MongoDbSettings();
        ConnectionString = string.IsNullOrWhiteSpace(settings.ConnectionString) ? "mongodb://localhost:27017" : settings.ConnectionString;
        DatabaseName = string.IsNullOrWhiteSpace(settings.DatabaseName) ? "MobilePhoneSalesManager" : settings.DatabaseName;

        var clientSettings = MongoClientSettings.FromConnectionString(ConnectionString);
        clientSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        Client = new MongoClient(clientSettings);
        Database = Client.GetDatabase(DatabaseName);

        EnsureIndexes();
    }

    public IMongoCollection<ProductDocument> Products => Database.GetCollection<ProductDocument>("Products");
    public IMongoCollection<PhoneDetailDocument> PhoneDetails => Database.GetCollection<PhoneDetailDocument>("PhoneDetails");
    public IMongoCollection<ProductReviewDocument> ProductReviews => Database.GetCollection<ProductReviewDocument>("ProductReviews");
    public IMongoCollection<InvoiceDocument> Invoices => Database.GetCollection<InvoiceDocument>("Invoices");
    public IMongoCollection<AccountDocument> Accounts => Database.GetCollection<AccountDocument>("Accounts");
    public IMongoCollection<BuyerOrderDocument> BuyerOrders => Database.GetCollection<BuyerOrderDocument>("BuyerOrders");
    public IMongoCollection<StockUnitDocument> StockUnits => Database.GetCollection<StockUnitDocument>("StockUnits");
    public IMongoCollection<VoucherDocument> Vouchers => Database.GetCollection<VoucherDocument>("Vouchers");
    public IMongoCollection<SupportConversationDocument> SupportConversations => Database.GetCollection<SupportConversationDocument>("SupportConversations");
    public IMongoCollection<AdvertisementDocument> Advertisements => Database.GetCollection<AdvertisementDocument>("Advertisements");
    public IMongoCollection<NewsDocument> News => Database.GetCollection<NewsDocument>("News");
    public IMongoCollection<PaymentTransaction> Payments => Database.GetCollection<PaymentTransaction>("Payments");

    private void EnsureIndexes()
    {
        try
        {
            Payments.Indexes.CreateMany([
                new CreateIndexModel<PaymentTransaction>(Builders<PaymentTransaction>.IndexKeys.Ascending(x => x.OrderId)),
                new CreateIndexModel<PaymentTransaction>(Builders<PaymentTransaction>.IndexKeys.Ascending(x => x.PaymentCode), new CreateIndexOptions { Unique = true }),
                new CreateIndexModel<PaymentTransaction>(Builders<PaymentTransaction>.IndexKeys.Descending(x => x.CreatedAt))
            ]);
            BuyerOrders.Indexes.CreateOne(new CreateIndexModel<BuyerOrderDocument>(Builders<BuyerOrderDocument>.IndexKeys.Ascending(x => x.AccountId)));
            StockUnits.Indexes.CreateOne(new CreateIndexModel<StockUnitDocument>(Builders<StockUnitDocument>.IndexKeys.Ascending(x => x.ProductId)));
            ProductReviews.Indexes.CreateOne(new CreateIndexModel<ProductReviewDocument>(Builders<ProductReviewDocument>.IndexKeys.Ascending(x => x.ProductId)));
        }
        catch
        {
            // Ignore index creation errors during startup if server is temporarily unavailable
        }
    }
}
