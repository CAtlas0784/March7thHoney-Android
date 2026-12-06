using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using March7thHoney.Database.Account;
using March7thHoney.Util;
using MimeKit;

/// <summary>
///     Account emails carry reset and verification tokens, so their links must use Email.PublicBaseUrl and never
///     the Host header of the request that triggered them.
/// </summary>
internal static class EmailLinkRegression
{
    public static async Task Run(HttpClient client, string password, Action<string, bool> check)
    {
        var auth = ConfigManager.Config.ServerOption.Auth;
        var email = auth.Email;
        var emailRateLimit = auth.AntiAbuse.EmailRateLimitEnabled;
        var requireCode = auth.RequireEmailCodeForRegistration;
        var autoCreateUser = ConfigManager.Config.ServerOption.AutoCreateUser;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = new CancellationTokenSource();
        var received = new List<MimeMessage>();
        var smtp = FakeSmtp(listener, received, stop.Token);
        try
        {
            auth.AntiAbuse.EmailRateLimitEnabled = false;
            email.Enabled = true;
            email.Smtp.Host = "127.0.0.1";
            email.Smtp.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            email.Smtp.EnableSsl = false;
            email.Smtp.Username = "";
            email.Smtp.FromAddress = "noreply@example.test";

            var account = AccountHelper.CreateAccount("MailVictim", "mail.victim@example.test", password, 0, null,
                identityKeys: AccountBanHelper.BuildIdentityKeys(["mail-victim-device"], "192.0.2.250"));
            account.MarkEmailVerified();

            async Task<int> Forgot()
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/account/password/forgot")
                {
                    Content = JsonContent.Create(new { username = "MailVictim", email = "mail.victim@example.test" })
                };
                request.Headers.Host = "evil.example";
                using var response = await client.SendAsync(request);
                lock (received) return received.Count;
            }

            email.PublicBaseUrl = "";
            check("password reset email is refused while Email.PublicBaseUrl is empty", await Forgot() == 0);
            email.PublicBaseUrl = "evil.example";
            check("password reset email is refused while Email.PublicBaseUrl is not an absolute URL", await Forgot() == 0);
            email.PublicBaseUrl = "javascript:alert(1)";
            check("password reset email is refused for a non-http(s) Email.PublicBaseUrl", await Forgot() == 0);

            email.PublicBaseUrl = "https://sr.example.test/";
            var sent = await Forgot() == 1;
            MimeMessage? message;
            lock (received) message = received.LastOrDefault();
            var expected = $"https://sr.example.test/login-platform/reset-password.html?uid={account.Uid}&";
            check("password reset link uses Email.PublicBaseUrl instead of the request Host",
                sent && message != null &&
                (message.TextBody ?? "").Contains(expected, StringComparison.Ordinal) &&
                (message.HtmlBody ?? "").Contains(expected.Replace("&", "&amp;"), StringComparison.Ordinal) &&
                !(message.TextBody + message.HtmlBody).Contains("evil.example", StringComparison.OrdinalIgnoreCase));

            auth.RequireEmailCodeForRegistration = true;
            const string address = "registration-mailbox@example.test";
            async Task<JsonElement> Post(string path, object payload)
            {
                using var response = await client.PostAsJsonAsync(path, payload);
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return doc.RootElement.Clone();
            }
            Task<JsonElement> Register(string mailbox, string challenge, string code) => Post("/account/register", new
            {
                username = "verified-new-player", email = mailbox, password, device_id = "email-registration-fixture",
                email_challenge = challenge, email_code = code
            });
            static bool Ok(JsonElement result) => result.GetProperty("retcode").GetInt32() == 0;
            check("missing email proof creates no account", !Ok(await Register(address, "", "")) &&
                AccountData.GetAccountByUserName("verified-new-player") == null);
            check("client-supplied verified flags are not email proof", !Ok(await Post(
                "/account/ma-passport/api/webRegisterByPassword", new
                {
                    username = "unproven-player", email = "unproven@example.test", password,
                    device_id = "unproven-device", email_verified = true
                })) && AccountData.GetAccountByUserName("unproven-player") == null);
            var reply = await Post("/account/register/email-code", new { email = address });
            var id = reply.GetProperty("data").GetString()!;
            MimeMessage codeMail;
            lock (received) codeMail = received.Last();
            var code = Regex.Match(codeMail.TextBody ?? "", @"(?<!\d)\d{8}(?!\d)").Value;
            check("registration code reaches only the test mailbox, not the HTTP response",
                Ok(reply) && codeMail.To.Mailboxes.Single().Address == address && code.Length == 8 &&
                !reply.ToString().Contains(code, StringComparison.Ordinal));
            var wrong = code == "00000000" ? "00000001" : "00000000";
            check("wrong code and changed mailbox cannot create a UID",
                !Ok(await Register(address, id, wrong)) && !Ok(await Register("other-mailbox@example.test", id, code)) &&
                AccountData.GetAccountByUserName("verified-new-player") == null);
            var attempts = await Task.WhenAll(Register(address, id, code), Register(address, id, code));
            var newAccount = AccountData.GetAccountByEmail(address);
            check("concurrent redemption creates one verified account", attempts.Count(Ok) == 1 &&
                newAccount is { IsEmailVerified: true, EmailVerifiedAt: > 0 } && newAccount.CanLogin());
            ConfigManager.Config.ServerOption.AutoCreateUser = true;
            check("game auto-create cannot register an unverified address",
                !Ok(await Post("/hkrpg_global/mdk/shield/api/login", new
                {
                    account = "code-policy-auto-user", password, device_id = "auto-code-policy", is_crypto = false
                })) && AccountData.GetAccountByUserName("code-policy-auto-user") == null);
            var original = AccountHelper.CreateAccount("DirectBind", "legacy@autocreate.local", password, 0, null);
            var peer = AccountHelper.CreateAccount("DirectPeer", "peer@autocreate.local", password, 0, null);
            using var player = new HttpClient { BaseAddress = client.BaseAddress };
            player.DefaultRequestHeaders.Add("Origin", client.BaseAddress!.GetLeftPart(UriPartial.Authority));
            player.DefaultRequestHeaders.Add("X-M7-Console", "browser");
            async Task<JsonElement> Browser(string path, object body)
            {
                using var response = await player.PostAsJsonAsync(path, body);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            const string target = "optional@example.test";
            await Browser("/player/login", new { identifier = original.Username, password });
            var issued = await Browser("/player/email/code", new { email = target });
            var challenge = issued.GetProperty("data").GetString()!;
            string digits;
            lock (received) digits = Regex.Match(received.Last().TextBody ?? "", @"(?<!\d)\d{8}(?!\d)").Value;
            check("console issues mailbox proof without creating or changing an account",
                Ok(issued) && digits.Length == 8 && !issued.ToString().Contains(digits) && !original.IsEmailVerified);
            Task<JsonElement> Bind(string mail, string pass, string otp) => Browser("/player/email/bind",
                new { email = mail, password = pass, challenge, code = otp });
            await Browser("/player/login", new { identifier = peer.Username, password });
            check("one UID cannot redeem another UID's console proof", !Ok(await Bind(target, password, digits)) && !peer.IsEmailVerified);
            await Browser("/player/login", new { identifier = original.Username, password });
            check("direct bind rejects wrong password, changed mailbox and registration use",
                !Ok(await Bind(target, "wrong", digits)) && !Ok(await Bind("other@example.test", password, digits)) &&
                !Ok(await Register(target, challenge, digits)) && !original.IsEmailVerified);
            check("console verifies existing UID without any website owner or deadline",
                Ok(await Bind(target, password, digits)) && original.WebsiteBindingOwner == null &&
                original.IsEmailVerified && AccountData.GetAccountByEmail(target)?.Uid == original.Uid && original.VerifyPassword(password));
            check("verified mailbox cannot be replaced or proof replayed", !Ok(await Bind(target, password, digits)) &&
                !Ok(await Browser("/player/email/code", new { email = "replace@example.test" })));
            email.Enabled = false;
            check("unavailable SMTP does not create a UID or return usable registration proof",
                !Ok(await Post("/account/register/email-code", new { email = "mailer-off@example.test" })) &&
                AccountData.GetAccountByEmail("mailer-off@example.test") == null);
        }
        finally
        {
            email.Enabled = false;
            email.PublicBaseUrl = "";
            email.Smtp.Host = "";
            auth.AntiAbuse.EmailRateLimitEnabled = emailRateLimit;
            auth.RequireEmailCodeForRegistration = requireCode;
            ConfigManager.Config.ServerOption.AutoCreateUser = autoCreateUser;
            stop.Cancel();
            listener.Stop();
            try { await smtp; } catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
        }
    }

    // Minimal SMTP endpoint that records each message instead of delivering it.
    private static async Task FakeSmtp(TcpListener listener, List<MimeMessage> received, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using var tcp = await listener.AcceptTcpClientAsync(token);
            await using var stream = tcp.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 localhost");
            while (await reader.ReadLineAsync(token) is { } line)
            {
                var verb = line.Split(' ')[0].ToUpperInvariant();
                if (verb == "DATA")
                {
                    await writer.WriteLineAsync("354 end with .");
                    var data = new StringBuilder();
                    while (await reader.ReadLineAsync(token) is { } body && body != ".")
                        data.Append(body.StartsWith("..", StringComparison.Ordinal) ? body[1..] : body).Append("\r\n");
                    var message = await MimeMessage.LoadAsync(new MemoryStream(Encoding.ASCII.GetBytes(data.ToString())), token);
                    lock (received) received.Add(message);
                    await writer.WriteLineAsync("250 queued");
                }
                else if (verb == "QUIT")
                {
                    await writer.WriteLineAsync("221 bye");
                    break;
                }
                else
                {
                    await writer.WriteLineAsync("250 ok");
                }
            }
        }
    }
}
