using Kalgee.Application.Auth;
using Kalgee.Domain.Users;

namespace Kalgee.UnitTests.Auth;

public sealed class IdentifierTests
{
    [Theory]
    [Trait("Scenario", "BE-T-022")]
    [InlineData(" A@B.com ", "a@b.com")]
    [InlineData("first.last+tag@Example.CO.IN", "first.last+tag@example.co.in")]
    [InlineData("no-at-sign", null)]
    [InlineData("@b.com", null)]
    [InlineData("a@b", null)]
    [InlineData("a@b@c.com", null)]
    [InlineData("a b@c.com", null)]
    [InlineData("a@.com", null)]
    [InlineData("a@b.", null)]
    [InlineData("", null)]
    public void Email_Normalize(string input, string? expected) => Assert.Equal(expected, EmailAddress.Normalize(input));

    [Theory]
    [Trait("Scenario", "BE-T-022")]
    [InlineData("9800000000", "+919800000000")]
    [InlineData("+91 98000 00000", "+919800000000")]
    [InlineData("98000-00000", "+919800000000")]
    [InlineData("12345", null)]
    [InlineData("1234567890", null)]
    [InlineData("98000000001", null)]
    [InlineData("+44 98000 00000", null)]
    [InlineData("98000abcde", null)]
    [InlineData("", null)]
    public void Mobile_Normalize(string input, string? expected) => Assert.Equal(expected, MobileNumber.Normalize(input));

    [Theory]
    [Trait("Scenario", "BE-T-030")]
    [InlineData("asha.admin@example.test", "a***@e***.test")]
    [InlineData("+919800000001", "+91******0001")]
    [InlineData("something typed wrongly", "***")]
    [InlineData("", "***")]
    public void Mask_HidesTheIdentifier(string input, string expected) => Assert.Equal(expected, IdentifierMasker.Mask(input));

    [Theory]
    [Trait("Scenario", "BE-007")]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("all lower case words", true)]
    [InlineData("ASHA@Example.test", false)]
    [InlineData("+919800000001", false)]
    [InlineData("9800000001", false)]
    [InlineData("98000 00001", false)]
    public void PasswordPolicy_LengthOnly_AndNotTheOwnIdentifier(string candidate, bool accepted) =>
        Assert.Equal(accepted, PasswordPolicy.Check(candidate, "asha@example.test", "+919800000001") is null);

    [Fact]
    [Trait("Scenario", "BE-007")]
    public void PasswordPolicy_AtMost128Characters()
    {
        Assert.Null(PasswordPolicy.Check(new string('a', 128), "asha@example.test", null));
        Assert.NotNull(PasswordPolicy.Check(new string('a', 129), "asha@example.test", null));
    }
}

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Scenario", "BE-007")]
    public void CompanyUsers_CarryACompany_AndStartInvited_TheSuperAdminHasNone()
    {
        var company = Guid.NewGuid();

        var staff = User.CreateCompanyUser(company, RoleKind.Staff, "Test User", "test@example.test");
        var owner = User.CreateSuperAdmin("Owner", "owner@example.test");

        Assert.Equal(company, staff.CompanyId);
        Assert.Equal(UserStatus.Invited, staff.Status);
        Assert.Null(owner.CompanyId);
        Assert.Throws<ArgumentException>(() => User.CreateCompanyUser(Guid.Empty, RoleKind.Staff, "x", "x@example.test"));
        Assert.Throws<ArgumentException>(() => User.CreateCompanyUser(company, RoleKind.SuperAdmin, "x", "x@example.test"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-026")]
    public void FailedLogins_FifthLocks_AndAnExpiredLockStartsCountingAgain()
    {
        var user = User.CreateSuperAdmin("Owner", "owner@example.test");

        var locked = Enumerable.Range(0, 5).Select(_ => user.RegisterFailedLogin(Now)).ToList();

        Assert.Equal([false, false, false, false, true], locked);
        Assert.Equal(900, user.LockoutSecondsLeft(Now));
        Assert.False(user.IsLockedOut(Now.AddMinutes(15)));
        Assert.False(user.RegisterFailedLogin(Now.AddMinutes(15)));
        Assert.Equal(1, user.FailedLoginCount);
    }

    [Theory]
    [Trait("Scenario", "BE-T-026")]
    [InlineData(14, 5)]
    [InlineData(15, 1)]
    public void FailedLogins_CountStartsAgainOnlyAfterFifteenQuietMinutes(int quietMinutes, int expected)
    {
        var user = User.CreateSuperAdmin("Owner", "owner@example.test");
        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedLogin(Now);
        }

        user.RegisterFailedLogin(Now.AddMinutes(quietMinutes));

        Assert.Equal(expected, user.FailedLoginCount);
    }
}
