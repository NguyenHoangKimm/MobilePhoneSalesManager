using System.Collections.Concurrent;
using System.Threading.Channels;
using MongoDB.Driver;
using QuanLyBanDienThoai.Models;

namespace QuanLyBanDienThoai.Services;

public sealed class SupportChatService(MongoDbContext db)
{
    private readonly ConcurrentDictionary<Guid, ChatSubscription> _subscriptions = new();

    public List<SupportConversation> Conversations()
    {
        return db.SupportConversations.Find(FilterDefinition<SupportConversationDocument>.Empty)
            .ToList()
            .Where(x => x.Messages.Count > 0)
            .Select(x =>
            {
                var last = x.Messages.Last();
                var unread = x.Messages.Count(m => m.Id > x.AdminRead && m.Role == "User");
                return new SupportConversation(x.Id, x.Name, last.Text, last.At, unread);
            })
            .OrderByDescending(x => x.UpdatedAt)
            .ToList();
    }

    public bool Exists(string id) => db.SupportConversations.Find(x => x.Id == id).Any();

    public void NotifyChanged(string accountId) => Publish(accountId);

    public List<SupportMessage> Messages(string id, long after = 0, long? before = null)
    {
        var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
        if (conversation == null) return [];
        return conversation.Messages
            .Where(x => x.Id > after && (before == null || x.Id < before))
            .TakeLast(before != null || after == 0 ? 50 : 200)
            .Select(Map)
            .ToList();
    }

    public int Unread(string id)
    {
        var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
        if (conversation == null) return 0;
        return conversation.Messages.Count(x => x.Id > conversation.CustomerRead && x.Role == "Admin");
    }

    public SupportChatState State(string id)
    {
        var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
        return new SupportChatState(conversation?.ContextVersion ?? 0, conversation?.Context);
    }

    public void SelectContext(string id, string name, bool admin, SupportContext? context, string clientId)
    {
        lock (PrivateXmlStore.Gate)
        {
            var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
            if (context == null && conversation == null) return;
            if (conversation == null)
            {
                if (admin) throw new InvalidOperationException("Cuộc hội thoại không còn tồn tại.");
                conversation = new SupportConversationDocument { Id = id, Name = name };
            }

            var role = admin ? "Admin" : "User";
            if (conversation.Messages.Any(x => x.ClientId == clientId && x.Role == role)) return;
            if (conversation.Context?.Kind == context?.Kind && conversation.Context?.ReferenceId == context?.ReferenceId) return;

            var next = (conversation.Messages.LastOrDefault()?.Id ?? 0) + 1;
            conversation.Context = context;
            conversation.ContextVersion = next;
            var text = context == null ? "Đã bỏ nội dung đang tư vấn." : context.Kind == "Product" ? "Đã chọn sản phẩm cần tư vấn." : "Đã chọn đơn hàng cần hỗ trợ.";
            conversation.Messages.Add(new SupportMessageDocument
            {
                Id = next,
                Role = role,
                Name = name,
                ClientId = clientId,
                At = DateTimeOffset.UtcNow,
                Kind = context == null ? "ContextCleared" : "Context",
                Text = text,
                Context = context
            });

            db.SupportConversations.ReplaceOne(x => x.Id == conversation.Id, conversation, new ReplaceOptions { IsUpsert = true });
        }
        Publish(id);
    }

    public SupportMessage Send(string id, string name, bool admin, string text, string clientId, SupportContext? currentContext, long? contextVersion = null)
    {
        SupportMessage result;
        lock (PrivateXmlStore.Gate)
        {
            var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
            if (conversation == null)
            {
                if (admin) throw new InvalidOperationException("Cuộc hội thoại không còn tồn tại.");
                conversation = new SupportConversationDocument { Id = id, Name = name };
            }

            var role = admin ? "Admin" : "User";
            var duplicate = conversation.Messages.FirstOrDefault(x => x.ClientId == clientId && x.Role == role);
            if (duplicate != null) return Map(duplicate);

            if (contextVersion.HasValue && contextVersion != conversation.ContextVersion)
                throw new InvalidOperationException("Nội dung tư vấn vừa thay đổi. Hãy kiểm tra thẻ phía trên rồi gửi lại; tin nhắn của bạn vẫn được giữ.");

            var msg = new SupportMessageDocument
            {
                Id = (conversation.Messages.LastOrDefault()?.Id ?? 0) + 1,
                Role = role,
                Name = name,
                ClientId = clientId,
                At = DateTimeOffset.UtcNow,
                Kind = "Text",
                Text = text.Trim(),
                Context = currentContext
            };
            conversation.Messages.Add(msg);
            db.SupportConversations.ReplaceOne(x => x.Id == conversation.Id, conversation, new ReplaceOptions { IsUpsert = true });
            result = Map(msg);
        }
        Publish(id);
        return result;
    }

    public void MarkRead(string id, bool admin, long through)
    {
        lock (PrivateXmlStore.Gate)
        {
            var conversation = db.SupportConversations.Find(x => x.Id == id).FirstOrDefault();
            if (conversation == null) return;
            var last = conversation.Messages.LastOrDefault()?.Id ?? 0;
            var clamped = Math.Min(through, last);
            if (admin)
            {
                var updated = Math.Max(conversation.AdminRead, clamped);
                db.SupportConversations.UpdateOne(x => x.Id == id, Builders<SupportConversationDocument>.Update.Set(x => x.AdminRead, updated));
            }
            else
            {
                var updated = Math.Max(conversation.CustomerRead, clamped);
                db.SupportConversations.UpdateOne(x => x.Id == id, Builders<SupportConversationDocument>.Update.Set(x => x.CustomerRead, updated));
            }
        }
    }

    public ChatSubscription Subscribe(string accountId, bool admin)
    {
        if (_subscriptions.Values.Count(x => x.AccountId == accountId) >= 8)
            throw new InvalidOperationException("Bạn đang mở quá nhiều cửa sổ chat.");
        var id = Guid.NewGuid();
        var subscription = new ChatSubscription(accountId, admin, () => _subscriptions.TryRemove(id, out _));
        _subscriptions[id] = subscription;
        return subscription;
    }

    private void Publish(string conversationId)
    {
        foreach (var subscription in _subscriptions.Values)
            if (subscription.IsAdmin || subscription.AccountId == conversationId) subscription.Channel.Writer.TryWrite(conversationId);
    }

    private static SupportMessage Map(SupportMessageDocument x) =>
        new(x.Id, x.Role, x.Name, x.Text, x.At, x.ClientId, x.Context, x.Kind);
}

public sealed class ChatSubscription(string accountId, bool admin, Action onDispose) : IDisposable
{
    public string AccountId { get; } = accountId;
    public bool IsAdmin { get; } = admin;
    public Channel<string> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<string>(new BoundedChannelOptions(16) { FullMode = BoundedChannelFullMode.DropOldest });
    public void Dispose() { onDispose(); Channel.Writer.TryComplete(); }
}
