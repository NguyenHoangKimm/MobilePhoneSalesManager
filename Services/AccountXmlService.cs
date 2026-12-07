using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class AccountXmlService
{
    private readonly MongoDbContext _db;
    private readonly PrivateXmlStore _store;
    private readonly PasswordHasher<AccountRecord> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }));
    private readonly string _dummyHash;

    public AccountXmlService(MongoDbContext db, PrivateXmlStore store)
    {
        _db = db;
        _store = store;
        _dummyHash = _hasher.HashPassword(new(), Guid.NewGuid().ToString());
        lock (PrivateXmlStore.Gate)
        {
            if (!HasAdmin && !File.Exists(SetupKeyPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SetupKeyPath)!);
                File.WriteAllText(SetupKeyPath, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            }
        }
    }

    public string SetupKeyPath => _store.PathFor("AdminSetup.key");
    public bool HasAdmin => _db.Accounts.Find(x => x.Role == "Admin").Any();
    public int CustomerCount => (int)_db.Accounts.CountDocuments(x => x.Role == "User");

    public List<AdminCustomer> Customers() => _db.Accounts.Find(x => x.Role == "User")
        .ToList()
        .Select(x => new AdminCustomer(x.Id, x.Username, x.FullName, x.Email, x.Phone, x.Address, x.CreatedAt))
        .OrderByDescending(x => x.CreatedAt)
        .ToList();

    public AccountRecord? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var doc = _db.Accounts.Find(x => x.Id == id).FirstOrDefault();
        return doc == null ? null : Map(doc);
    }

    public AccountRecord? Authenticate(string username, string password)
    {
        lock (PrivateXmlStore.Gate)
        {
            var all = _db.Accounts.Find(FilterDefinition<AccountDocument>.Empty).ToList();
            var doc = all.FirstOrDefault(x => Equal(x.Username, username) || Equal(x.Email, username));
            if (doc == null)
            {
                _hasher.VerifyHashedPassword(new(), _dummyHash, password);
                return null;
            }
            var account = Map(doc);
            if (doc.LockedUntil.HasValue && doc.LockedUntil.Value > DateTimeOffset.UtcNow) return null;

            var result = _hasher.VerifyHashedPassword(account, account.PasswordHash, password);
            if (result == PasswordVerificationResult.Failed)
            {
                var failures = doc.Failures + 1;
                var update = failures >= 5
                    ? Builders<AccountDocument>.Update.Set(x => x.Failures, 0).Set(x => x.LockedUntil, DateTimeOffset.UtcNow.AddMinutes(15))
                    : Builders<AccountDocument>.Update.Set(x => x.Failures, failures);
                _db.Accounts.UpdateOne(x => x.Id == doc.Id, update);
                return null;
            }

            var successUpdate = Builders<AccountDocument>.Update.Set(x => x.Failures, 0).Set(x => x.LockedUntil, null);
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                var rehash = _hasher.HashPassword(account, password);
                successUpdate = successUpdate.Set(x => x.PasswordHash, rehash);
                account.PasswordHash = rehash;
            }
            _db.Accounts.UpdateOne(x => x.Id == doc.Id, successUpdate);
            return account;
        }
    }

    public string? Register(RegisterInput input, bool admin = false, string? setupKey = null)
    {
        lock (PrivateXmlStore.Gate)
        {
            if (admin && (HasAdmin || !File.Exists(SetupKeyPath) || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(setupKey ?? "")),
                SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(SetupKeyPath).Trim())))))
                return "Mã khởi tạo không hợp lệ hoặc quản trị viên đã được tạo.";

            var all = _db.Accounts.Find(FilterDefinition<AccountDocument>.Empty).ToList();
            if (all.Any(x => Equal(x.Username, input.Username) || Equal(x.Email, input.Email)))
                return "Tên đăng nhập hoặc email đã được sử dụng.";

            var account = new AccountRecord { Id = Guid.NewGuid().ToString("N") };
            var doc = new AccountDocument
            {
                Id = account.Id,
                Username = input.Username.Trim(),
                FullName = input.FullName.Trim(),
                Email = input.Email.Trim(),
                Phone = input.Phone.Trim(),
                Address = (input.Address ?? "").Trim(),
                Role = admin ? "Admin" : "User",
                SecurityStamp = Guid.NewGuid().ToString("N"),
                PasswordHash = _hasher.HashPassword(account, input.Password),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _db.Accounts.InsertOne(doc);
            if (admin && File.Exists(SetupKeyPath)) File.Delete(SetupKeyPath);
            return null;
        }
    }

    public string? UpdateProfile(string id, ProfileInput input)
    {
        lock (PrivateXmlStore.Gate)
        {
            var all = _db.Accounts.Find(FilterDefinition<AccountDocument>.Empty).ToList();
            var doc = all.First(x => x.Id == id);
            if (all.Any(x => x.Id != id && Equal(x.Email, input.Email))) return "Email đã được sử dụng.";

            var update = Builders<AccountDocument>.Update
                .Set(x => x.FullName, input.FullName.Trim())
                .Set(x => x.Email, input.Email.Trim())
                .Set(x => x.Phone, input.Phone.Trim())
                .Set(x => x.Address, (input.Address ?? "").Trim());
            _db.Accounts.UpdateOne(x => x.Id == doc.Id, update);
            return null;
        }
    }

    public bool ChangePassword(string id, string currentPassword, string password)
    {
        lock (PrivateXmlStore.Gate)
        {
            var doc = _db.Accounts.Find(x => x.Id == id).First();
            var account = Map(doc);
            if (_hasher.VerifyHashedPassword(account, account.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
                return false;

            var update = Builders<AccountDocument>.Update
                .Set(x => x.PasswordHash, _hasher.HashPassword(account, password))
                .Set(x => x.SecurityStamp, Guid.NewGuid().ToString("N"));
            _db.Accounts.UpdateOne(x => x.Id == doc.Id, update);
            return true;
        }
    }

    private static bool Equal(string? left, string right) => string.Equals(left, right.Trim(), StringComparison.OrdinalIgnoreCase);

    private static AccountRecord Map(AccountDocument x) => new()
    {
        Id = x.Id,
        Username = x.Username,
        FullName = x.FullName,
        Email = x.Email,
        Phone = x.Phone,
        Address = x.Address,
        Role = x.Role,
        PasswordHash = x.PasswordHash,
        SecurityStamp = x.SecurityStamp
    };
}
