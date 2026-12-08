using System.Text.RegularExpressions;
using CafeOrdering.Application.Security;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Tables;

namespace CafeOrdering.Tests;

public class TokenGeneratorTests
{
    private readonly SecureTokenGenerator _gen = new();

    [Fact]
    public void Session_tokens_are_unique_url_safe_256_bit_and_pass_the_domain_policy()
    {
        var tokens = Enumerable.Range(0, 2000).Select(_ => _gen.NewSessionToken()).ToList();

        Assert.Equal(tokens.Count, tokens.Distinct().Count());
        Assert.All(tokens, t =>
        {
            Assert.Matches(new Regex("^[A-Za-z0-9_-]{43}$"), t); // 32 bytes -> 43 base64url chars
            Assert.True(SessionTokenPolicy.IsStrong(t));
        });
    }

    [Fact]
    public void Join_pins_are_always_six_digits_including_leading_zeros()
    {
        var pins = Enumerable.Range(0, 5000).Select(_ => _gen.NewJoinPin()).ToList();
        Assert.All(pins, p =>
        {
            Assert.Equal(6, p.Length);
            Assert.True(p.All(char.IsAsciiDigit));
        });
    }

    [Fact]
    public void Table_codes_are_unguessable_slugs_accepted_by_the_domain()
    {
        var codes = Enumerable.Range(0, 500).Select(_ => _gen.NewTableCode()).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c =>
        {
            Assert.Matches(new Regex("^[a-z0-9]{12}$"), c);
            Assert.NotNull(Table.Create(c, 1, "Hall", _gen.NewJoinPin()));
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]            // low entropy
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789 with spaces")]       // illegal characters
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789/+==abcdef")]         // not url-safe
    public void Weak_or_malformed_tokens_are_rejected_by_the_domain(string? token)
    {
        Assert.False(SessionTokenPolicy.IsStrong(token));
        var table = Table.Create(_gen.NewTableCode(), 1, "Hall", _gen.NewJoinPin());

        var ex = Assert.ThrowsAny<DomainException>(() => table.StartSession(token!, Cafe.T0));

        Assert.Equal(DomainErrors.Validation, ex.Code);
        Assert.Empty(table.Sessions);
        Assert.Equal(CafeOrdering.Domain.Enums.TableStatus.Available, table.Status);
    }

    [Fact]
    public void Overlong_tokens_are_rejected()
    {
        Assert.False(SessionTokenPolicy.IsStrong(new string('a', 64) + _gen.NewSessionToken() + _gen.NewSessionToken()));
    }
}
