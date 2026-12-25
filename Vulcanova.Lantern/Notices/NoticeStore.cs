using LiteDB;

namespace Vulcanova.Lantern.Notices;

public sealed class NoticeStore(LiteDatabase database, TimeProvider time)
{
    private readonly ILiteCollection<Notice> _notices = database.GetCollection<Notice>("notices");

    public IReadOnlyList<Notice> GetAll() => _notices.FindAll().OrderByDescending(x => x.CreatedAt).ToArray();

    public IReadOnlyList<Notice> GetActive()
    {
        var now = time.GetUtcNow().UtcDateTime;

        return GetAll()
            .Where(x => x.GetStatus(now) == NoticeStatus.Active)
            .OrderByDescending(x => x.Level)
            .ThenByDescending(x => x.StartsAt ?? x.CreatedAt)
            .ToArray();
    }

    public Notice? Find(Guid id) => _notices.FindById(id);

    public void Save(Notice notice) => _notices.Upsert(notice);

    public void Delete(Guid id) => _notices.Delete(id);
}
