using March7thHoney.Util;

namespace March7thHoney.Database.Account;

public static class LegacyEmailBinding
{
    public const long GraceSeconds = 14 * 24 * 60 * 60;

    public static long Deadline => ConfigManager.Config.ServerOption.Auth.LegacyEmailBindingStartsAt
        is > 0 and <= 253402300799 - GraceSeconds and var start ? start + GraceSeconds : 0;

    public static bool IsMailbox(string? address)
    {
        var at = address?.LastIndexOf('@') ?? -1;
        if (at <= 0) return false;
        var host = address![(at + 1)..];
        return host.Contains('.') && !host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) &&
               !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    public static bool HasVerifiedMailbox(AccountData account) => account.IsEmailVerified && IsMailbox(account.Email);

    public static bool NeedsBinding(AccountData account) => Deadline is > 0 and var deadline &&
        account.CreatedAt <= deadline - GraceSeconds && !HasVerifiedMailbox(account);

    public static bool IsOverdue(AccountData account, long now) => Deadline > 0 && now >= Deadline && NeedsBinding(account);

    public static string DenialMessage(AccountData account) => IsOverdue(account, Extensions.GetUnixSec())
        ? $"请绑定已验证邮箱后重新登录，原 UID 和存档已保留。 Link your existing account: {ConfigManager.Config.ServerOption.Auth.LegacyEmailBindingUrl}"
        : ConfigManager.Config.ServerOption.Auth.EmailVerificationRequiredMessage;
}
