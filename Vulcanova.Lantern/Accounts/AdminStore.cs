using System.Security.Cryptography;
using LiteDB;
using Microsoft.AspNetCore.Identity;

namespace Vulcanova.Lantern.Accounts;

public sealed class AdminStore
{
    private const string PasswordAlphabet = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int GeneratedPasswordLength = 20;

    private readonly ILiteCollection<Admin> _admins;
    private readonly PasswordHasher<Admin> _hasher = new();
    private readonly Lock _lock = new();
    private readonly Admin _nobody = new();

    public AdminStore(LiteDatabase database)
    {
        _admins = database.GetCollection<Admin>("admins");
        _nobody.PasswordHash = _hasher.HashPassword(_nobody, GeneratePassword());
    }

    public IReadOnlyList<Admin> GetAll() => _admins.FindAll().OrderBy(x => x.Name).ToArray();

    public Admin? Find(Guid id) => _admins.FindById(id);

    public Admin? FindByName(string name) =>
        _admins.FindAll().FirstOrDefault(x => x.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    public Admin? Authenticate(string name, string password)
    {
        var admin = FindByName(name);
        var isCorrect = Verify(admin ?? _nobody, password);

        return isCorrect ? admin : null;
    }

    public bool Verify(Admin admin, string password) =>
        _hasher.VerifyHashedPassword(admin, admin.PasswordHash, password) != PasswordVerificationResult.Failed;

    public string? Create(string name)
    {
        lock (_lock)
        {
            if (FindByName(name) != null)
            {
                return null;
            }

            var admin = new Admin { Name = name.Trim() };

            return SetGeneratedPassword(admin);
        }
    }

    public string SetGeneratedPassword(Admin admin)
    {
        var password = GeneratePassword();
        SetPassword(admin, password, mustChange: true);

        return password;
    }

    public void SetPassword(Admin admin, string password, bool mustChange = false)
    {
        admin.PasswordHash = _hasher.HashPassword(admin, password);
        admin.SessionStamp = Guid.NewGuid().ToString("N");
        admin.MustChangePassword = mustChange;
        _admins.Upsert(admin);
    }

    public bool Delete(Guid id)
    {
        lock (_lock)
        {
            return _admins.Count() > 1 && _admins.Delete(id);
        }
    }

    private static string GeneratePassword() => RandomNumberGenerator.GetString(PasswordAlphabet, GeneratedPasswordLength);
}
