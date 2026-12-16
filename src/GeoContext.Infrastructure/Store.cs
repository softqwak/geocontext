using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;

namespace GeoContext;

public sealed class Store(DbContextOptions<Store> options) : DbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<UsedNonce> Nonces => Set<UsedNonce>();
    public DbSet<LoginAttempt> Attempts => Set<LoginAttempt>();
    public static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string Digest(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public void Begin(string state, string browser, long now)
    {
        Attempts.Where(x=>x.Expires<=now).ExecuteDelete();
        Tickets.Where(x=>x.Expires<=now).ExecuteDelete();
        Nonces.Where(x=>x.Expires<=now).ExecuteDelete();
        Attempts.Add(new(Digest(state+":"+browser),now+300));
        SaveChanges();
    }

    public string? Exchange(string state, string browser, Verified proof, long now)
    {
        var id = Digest(state+":"+browser);
        using var tx = Database.BeginTransaction();
        if (Attempts.Where(x=>x.Id==id && x.Expires>now).ExecuteDelete()!=1) return null;
        var token = Token();
        Nonces.Add(new(proof.Subject+":"+proof.Nonce,proof.Expires+60));
        Tickets.Add(new(Digest(token),proof.Subject,now+1800));
        try { SaveChanges(); }
        catch (DbUpdateException e) when (e.InnerException is SqliteException {SqliteErrorCode:19}) { return null; }
        tx.Commit();
        return token;
    }

    public Ticket? Read(string? token,long now) => token is null ? null :
        Tickets.AsNoTracking().SingleOrDefault(x=>x.Id==Digest(token) && x.Expires>now);

    public static string ServiceDid(string path)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!File.Exists(path))
        {
            var temp = path+"."+Token();
            File.WriteAllBytes(temp,key.ExportPkcs8PrivateKey());
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp,UnixFileMode.UserRead|UnixFileMode.UserWrite);
            File.Move(temp,path);
        }
        key.ImportPkcs8PrivateKey(File.ReadAllBytes(path),out _);
        return Viewer.Did(key);
    }
}
