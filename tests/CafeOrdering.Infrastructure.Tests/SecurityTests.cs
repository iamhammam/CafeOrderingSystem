using CafeOrdering.Application.Abstractions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using CafeOrdering.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(1000);

    [Fact]
    public void Hashes_verify_and_use_a_random_salt()
    {
        var a = _hasher.Hash("Correct-Horse-1");
        var b = _hasher.Hash("Correct-Horse-1");

        Assert.NotEqual(a, b);
        Assert.StartsWith("pbkdf2-sha256$1000$", a);
        Assert.True(_hasher.Verify("Correct-Horse-1", a));
        Assert.True(_hasher.Verify("Correct-Horse-1", b));
        Assert.False(_hasher.Verify("correct-horse-1", a));
        Assert.False(_hasher.Verify("", a));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("pbkdf2-sha256$1000$AAAA")]
    [InlineData("pbkdf2-sha256$notanumber$AAAA$BBBB")]
    [InlineData("pbkdf2-sha256$1$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("md5$1000$AAAA$BBBB")]
    public void Malformed_hashes_never_verify_and_never_throw(string hash)
    {
        Assert.False(_hasher.Verify("anything", hash));
    }

    [Fact]
    public void A_tampered_hash_does_not_verify()
    {
        var hash = _hasher.Hash("Correct-Horse-1");
        var parts = hash.Split('$');
        parts[3] = Convert.ToBase64String(new byte[32]);
        Assert.False(_hasher.Verify("Correct-Horse-1", string.Join('$', parts)));
    }

    [Fact]
    public void Verification_uses_the_iterations_stored_in_the_hash()
    {
        var old = new Pbkdf2PasswordHasher(2000).Hash("Correct-Horse-1");
        Assert.True(new Pbkdf2PasswordHasher(5000).Verify("Correct-Horse-1", old));
    }

    [Fact]
    public void Too_few_iterations_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pbkdf2PasswordHasher(10));
    }
}

public class AuthenticatorTests
{
    private const string Password = "Sami-Password-2026";
    private readonly Pbkdf2PasswordHasher _hasher = new(1000);

    private async Task<(Env Env, Guid UserId)> ArrangeAsync(string username = "sami")
    {
        var env = await Env.CreateAsync();
        var userId = await env.UserIdAsync(UserRole.Staff);
        await using var db = env.Db();
        db.UserCredentials.Add(UserCredential.Create(userId, username, _hasher.Hash(Password), env.Clock.GetUtcNow()));
        await db.SaveChangesAsync();
        return (env, userId);
    }

    private Authenticator Auth(Env env, CafeDbContext db, int maxAttempts = 3) =>
        new Authenticator(db, _hasher, env.Clock, new AuthenticatorOptions { MaxFailedAttempts = maxAttempts, Lockout = TimeSpan.FromMinutes(15) });

    [Fact]
    public async Task Correct_credentials_succeed_and_username_is_case_insensitive()
    {
        var (env, userId) = await ArrangeAsync();
        using (env)
        {
            await using var db = env.Db();
            var result = await Auth(env, db).LoginAsync("  SaMi ", Password);

            Assert.False(result.LockedOut);
            Assert.Equal(userId, result.User!.Id);
            Assert.Equal(UserRole.Staff, result.User.Role);
        }
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_are_indistinguishable()
    {
        var (env, _) = await ArrangeAsync();
        using (env)
        {
            await using var db = env.Db();
            var auth = Auth(env, db);

            var wrong = await auth.LoginAsync("sami", "not-the-password");
            var unknown = await auth.LoginAsync("nobody", "whatever-password");

            Assert.Equal(wrong, unknown);
            Assert.Null(wrong.User);
            Assert.False(wrong.LockedOut);
        }
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_until_the_lockout_expires()
    {
        var (env, _) = await ArrangeAsync();
        using (env)
        {
            await using (var db = env.Db())
            {
                var auth = Auth(env, db, maxAttempts: 3);
                Assert.False((await auth.LoginAsync("sami", "bad-1")).LockedOut);
                Assert.False((await auth.LoginAsync("sami", "bad-2")).LockedOut);
                Assert.True((await auth.LoginAsync("sami", "bad-3")).LockedOut);   // third failure locks
                Assert.True((await auth.LoginAsync("sami", Password)).LockedOut);  // even the right password is refused
            }

            env.Clock.Advance(TimeSpan.FromMinutes(16));

            await using (var db = env.Db())
            {
                var result = await Auth(env, db).LoginAsync("sami", Password);
                Assert.NotNull(result.User);
            }
        }
    }

    [Fact]
    public async Task A_successful_login_resets_the_failure_counter()
    {
        var (env, _) = await ArrangeAsync();
        using (env)
        {
            await using var db = env.Db();
            var auth = Auth(env, db, maxAttempts: 3);

            await auth.LoginAsync("sami", "bad-1");
            await auth.LoginAsync("sami", "bad-2");
            Assert.NotNull((await auth.LoginAsync("sami", Password)).User);
            await auth.LoginAsync("sami", "bad-3");
            await auth.LoginAsync("sami", "bad-4");

            Assert.NotNull((await auth.LoginAsync("sami", Password)).User); // not locked: the counter restarted
        }
    }

    [Fact]
    public async Task Deactivated_users_cannot_log_in()
    {
        var (env, userId) = await ArrangeAsync();
        using (env)
        {
            await using (var db = env.Db())
            {
                var manager = await db.Users.FirstAsync(u => u.Role == UserRole.Manager);
                var user = await db.Users.FirstAsync(u => u.Id == userId);
                user.SetActive(manager, false, env.Clock.GetUtcNow());
                await db.SaveChangesAsync();
            }

            await using var db2 = env.Db();
            Assert.Null((await Auth(env, db2).LoginAsync("sami", Password)).User);
        }
    }

    [Fact]
    public async Task Usernames_are_unique_and_validated()
    {
        var (env, _) = await ArrangeAsync();
        using (env)
        {
            var other = await env.UserIdAsync(UserRole.Barista);
            await using var db = env.Db();
            db.UserCredentials.Add(UserCredential.Create(other, "SAMI", _hasher.Hash(Password), env.Clock.GetUtcNow()));
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Throws<ArgumentException>(() => UserCredential.Create(other, "ab", "hash", env.Clock.GetUtcNow()));
            Assert.Throws<ArgumentException>(() => UserCredential.Create(other, "bad name!", "hash", env.Clock.GetUtcNow()));
        }
    }
}

public class SeedAndBootstrapTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(1000);

    [Fact]
    public async Task Demo_seed_can_create_logins_for_every_user()
    {
        using var env = await Env.CreateAsync(seed: false);
        await using var db = env.Db();

        await DbInitializer.SeedDemoDataAsync(db, env.Tokens, env.Clock, _hasher, "Demo#2026-Cafe");

        var logins = await db.UserCredentials.Select(c => c.Username).OrderBy(n => n).ToListAsync();
        Assert.Equal(new[] { "bassam", "lina", "manager", "rania", "sami" }, logins);
        var manager = await db.UserCredentials.SingleAsync(c => c.Username == "manager");
        Assert.True(_hasher.Verify("Demo#2026-Cafe", manager.PasswordHash));
    }

    [Fact]
    public async Task Demo_seed_refuses_a_weak_password()
    {
        using var env = await Env.CreateAsync(seed: false);
        await using var db = env.Db();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            DbInitializer.SeedDemoDataAsync(db, env.Tokens, env.Clock, _hasher, "short"));
    }

    [Fact]
    public async Task Bootstrap_creates_the_first_manager_exactly_once()
    {
        using var env = await Env.CreateAsync(seed: false);
        await using (var db = env.Db())
        {
            Assert.True(await DbInitializer.EnsureBootstrapManagerAsync(db, _hasher, env.Clock, "owner", "A-Long-Owner-Password-1"));
        }
        await using (var db = env.Db())
        {
            Assert.False(await DbInitializer.EnsureBootstrapManagerAsync(db, _hasher, env.Clock, "other", "Another-Long-Password-2"));
            var user = await db.Users.SingleAsync();
            Assert.Equal(UserRole.Manager, user.Role);
            Assert.Equal("owner", (await db.UserCredentials.SingleAsync()).Username);
        }
    }

    [Fact]
    public async Task Bootstrap_refuses_a_weak_password()
    {
        using var env = await Env.CreateAsync(seed: false);
        await using var db = env.Db();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            DbInitializer.EnsureBootstrapManagerAsync(db, _hasher, env.Clock, "owner", "weak"));
    }
}
