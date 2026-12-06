using System.Net;

namespace March7thHoney.WebServer.Pages;

public static class RegistrationPage
{
    public static string Render(
        int minimumPasswordLength,
        string serverName,
        string registrationPageIcon,
        bool registrationEnabled, bool requireEmailCode)
    {
        var iconMarkup = LoginPlatformPage.RenderIconMarkup(registrationPageIcon, serverName);
        var disabledAttribute = registrationEnabled ? "" : " disabled";
        var registrationEnabledJson = registrationEnabled ? "true" : "false";
        var verificationFields = requireEmailCode ? $$"""
        <label for="email-code" data-i18n="reg.code">Email verification code</label>
        <div class="code-row">
          <input id="email-code" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="8" required{{disabledAttribute}}>
          <button id="send-code" type="button" data-i18n="reg.send"{{disabledAttribute}}>Send code</button>
        </div>
""" : "";

        var body = $$"""
{{LoginPlatformPage.Brand(iconMarkup, "lp.register", "Create account", serverName)}}
      <form id="register-form" autocomplete="on" novalidate>
        <label>
          <span data-i18n="lp.username">Username</span>
          <input id="username" name="username" autocomplete="username" required maxlength="64"{{disabledAttribute}}>
        </label>
        <label>
          <span data-i18n="lp.email">Email</span>
          <input id="email" name="email" type="email" autocomplete="email" required maxlength="254"{{disabledAttribute}}>
        </label>
{{verificationFields}}
        <label>
          <span data-i18n="lp.password">Password</span>
          <div class="input-row">
            <input id="password" name="password" type="password" autocomplete="new-password" required minlength="{{minimumPasswordLength}}"{{disabledAttribute}}>
            <button class="toggle" type="button" data-toggle="password" data-i18n="lp.show">Show</button>
          </div>
          <div id="strength" class="strength" data-score="0"><span></span><span></span><span></span><span></span></div>
          <p id="strength-label" class="hint"></p>
        </label>
        <label>
          <span data-i18n="lp.confirm_password">Confirm password</span>
          <input id="confirm-password" name="confirm_password" type="password" autocomplete="new-password" required minlength="{{minimumPasswordLength}}"{{disabledAttribute}}>
        </label>
        <p class="hint" id="password-hint"></p>
        <label class="remember-device"><input type="checkbox" id="remember-device" checked><span data-i18n="reg.remember">Stay signed in on this device</span></label>
        <button id="submit-button" class="primary" type="submit" data-i18n="lp.register"{{disabledAttribute}}>Create account</button>
        <p id="message" class="message" role="status" aria-live="polite"></p>
      </form>

      <div id="result" class="result">
        <div class="uid-box">
          <span data-i18n="reg.your_uid">Your UID</span>
          <code id="uid"></code>
        </div>
        <span id="next-step"></span>
      </div>

      <div class="links">
        <a href="/player/index.html" data-i18n="reg.console">Player console</a>
        <a href="/login-platform/forgot-password.html" data-i18n="lp.forgot_link">Forgot password?</a>
      </div>
""";

        var strings = """
    LP.extend({
      "zh-CN": {
        "reg.title": "注册",
        "reg.your_uid": "你的 UID",
        "reg.disabled": "当前未开放注册。",
        "reg.username_required": "请输入用户名。",
        "reg.email_required": "请输入邮箱。",
        "reg.code": "邮箱验证码",
        "reg.send": "发送验证码",
        "reg.sent": "验证码已发送，10 分钟内有效。请在本页填写邮件中的 8 位数字。",
        "reg.code_required": "请先向当前邮箱发送验证码，然后填写 8 位数字。",
        "reg.password_hint": "密码至少 {min} 个字符，建议混合大小写、数字和符号。",
        "reg.creating": "正在创建账号…",
        "reg.created": "账号已创建。",
        "reg.created_verify": "账号已创建，请先验证邮箱。",
        "reg.next_verify": "请查收邮件并完成验证后再登录游戏。",
        "reg.next_verify_failed": "需要验证邮箱，但验证邮件发送失败，请联系管理员。",
        "reg.remember": "在此设备保持登录（最多 2 小时；公用设备请取消）",
        "reg.console": "进入玩家控制台",
        "reg.next_login": "正在进入玩家控制台…",
        "reg.manual": "账号已创建，但未能自动登录。请进入玩家控制台，用用户名或邮箱登录，无需重新注册。"
      },
      "en": {
        "reg.title": "Register",
        "reg.your_uid": "Your UID",
        "reg.disabled": "Registration is currently closed.",
        "reg.username_required": "Username cannot be empty.",
        "reg.email_required": "Email cannot be empty.",
        "reg.code": "Email verification code",
        "reg.send": "Send code",
        "reg.sent": "Code sent. Enter the 8 digits from the email on this page within 10 minutes.",
        "reg.code_required": "Request a code for this email and enter its 8 digits.",
        "reg.password_hint": "At least {min} characters; mixing cases, digits and symbols is recommended.",
        "reg.creating": "Creating account…",
        "reg.created": "Account created.",
        "reg.created_verify": "Account created. Email verification required.",
        "reg.next_verify": "Check your email and verify the account before logging in.",
        "reg.next_verify_failed": "Email verification is required, but the verification email could not be sent. Contact an administrator.",
        "reg.remember": "Stay signed in on this device (up to 2 hours; uncheck on a shared device)",
        "reg.console": "Player console",
        "reg.next_login": "Opening the player console…",
        "reg.manual": "Account created, but automatic sign-in was unavailable. Open the player console and sign in with your username or email. Do not register again."
      }
    });
""";

        var script = $$"""
    (() => {
      const minimumPasswordLength = {{minimumPasswordLength}};
      const registrationEnabled = {{registrationEnabledJson}};
      const form = document.getElementById("register-form");
      const button = document.getElementById("submit-button");
      const message = document.getElementById("message");
      const result = document.getElementById("result");
      const uid = document.getElementById("uid");
      const nextStep = document.getElementById("next-step");
      const passwordHint = document.getElementById("password-hint");
      const emailInput = document.getElementById("email");
      const codeInput = document.getElementById("email-code");
      const sendCode = document.getElementById("send-code");
      let challenge = "", sentTo = "";
      let nextStepKey = "";

      LP.init();
      LP.bindStrength("password", "strength", "strength-label");
      const refreshText = () => {
        passwordHint.textContent = LP.t("reg.password_hint", { min: minimumPasswordLength });
        if (!registrationEnabled) LP.setMessage(message, LP.t("reg.disabled"), "error");
        if (nextStepKey) nextStep.textContent = LP.t(nextStepKey);
      };
      refreshText();
      document.addEventListener("lp:lang", refreshText);

      sendCode?.addEventListener("click", async () => {
        if (!emailInput.reportValidity()) return;
        const email = emailInput.value.trim();
        sendCode.disabled = true;
        try {
          const body = await LP.post("/account/register/email-code", { email }, playerBrowser.headers());
          challenge = body.data;
          sentTo = email.toLowerCase();
          codeInput.value = "";
          codeInput.focus();
          LP.setMessage(message, LP.t("reg.sent"), "success");
          window.setTimeout(() => { sendCode.disabled = false; }, 60000);
        } catch (error) {
          LP.setMessage(message, error.message || LP.t("lp.request_failed"), "error");
          sendCode.disabled = false;
        }
      });

      form.addEventListener("submit", async event => {
        event.preventDefault();
        result.classList.remove("show");

        if (!registrationEnabled) {
          LP.setMessage(message, LP.t("reg.disabled"), "error");
          return;
        }

        const username = document.getElementById("username").value.trim();
        const email = document.getElementById("email").value.trim();
        const password = document.getElementById("password").value;
        const confirmPassword = document.getElementById("confirm-password").value;

        if (!username) return LP.setMessage(message, LP.t("reg.username_required"), "error");
        if (!email) return LP.setMessage(message, LP.t("reg.email_required"), "error");
        if (codeInput && (!challenge || sentTo !== email.toLowerCase() || !/^\d{8}$/.test(codeInput.value)))
          return LP.setMessage(message, LP.t("reg.code_required"), "error");
        if (password.length < minimumPasswordLength) return LP.setMessage(message, LP.t("lp.password_min", { min: minimumPasswordLength }), "error");
        if (password !== confirmPassword) return LP.setMessage(message, LP.t("lp.password_mismatch"), "error");

        button.disabled = true;
        LP.setMessage(message, LP.t("reg.creating"), "");
        try {
          const body = await LP.post("/account/register", {
            username,
            email,
            email_challenge: challenge,
            email_code: codeInput?.value,
            password,
            confirm_password: confirmPassword,
            device_id: LP.getOrCreateDeviceId(),
            device_fp: LP.getDeviceFingerprint()
          });
          const accountUid = body.data?.account?.uid || body.data?.user_info?.aid || "";
          const verificationRequired = Boolean(body.data?.email_verification_required);
          const emailSent = Boolean(body.data?.email_sent);
          uid.textContent = accountUid;
          nextStepKey = verificationRequired ? (emailSent ? "reg.next_verify" : "reg.next_verify_failed") : "reg.next_login";
          nextStep.textContent = LP.t(nextStepKey);
          result.classList.add("show");
          LP.setMessage(message, LP.t(verificationRequired ? "reg.created_verify" : "reg.created"), "success");
          const remember = document.getElementById("remember-device").checked;
          form.reset();
          document.getElementById("strength").dataset.score = "0";
          document.getElementById("strength-label").textContent = "";
          if (!verificationRequired) {
            try {
              await LP.post("/player/login", { uid: accountUid, password, remember }, playerBrowser.headers());
              window.location.replace("/player/index.html");
            } catch {
              nextStepKey = "reg.manual";
              nextStep.textContent = LP.t(nextStepKey);
            }
          }
        } catch (error) {
          LP.setMessage(message, error instanceof Error ? error.message : LP.t("lp.request_failed"), "error");
        } finally {
          button.disabled = false;
        }
      });
    })();
""";

        return LoginPlatformPage.Wrap("Register", serverName, body, script, strings);
    }

    /// <summary>Kept for callers that resolved the icon through this page; the logic now lives in <see cref="LoginPlatformPage" />.</summary>
    public static string RenderIconMarkup(string configuredIcon, string serverName)
    {
        return LoginPlatformPage.RenderIconMarkup(configuredIcon, serverName);
    }
}
