# Account Cleanup and Device / IP Blocks

English | [简体中文](account-security.zh-CN.md)

This guide is for server administrators who delete accounts in bulk, block devices or IP addresses, or deploy the server behind a reverse proxy or as separate Dispatch and GameServer processes. It also describes the authentication behaviour after the upgrade and the admin API behind these functions.

The admin panel is at `/admin/index.html`; log in with the admin key.

## Bulk deletion

In **Accounts**, search by username, UID, IP, device ID and so on, then tick the accounts. The table header selects the current page, and **Select filtered** selects all matching accounts. The selection is kept across pages; changing the search term or filter conditions clears it.

Click **Delete selected**, check the list of UIDs and usernames, and type `DELETE`. Each batch holds at most 500 accounts. The operation revokes tokens, waits for online sessions to disconnect, then deletes each account and its game data in a transaction. The result shows the UIDs that succeeded, no longer existed and failed, separately; failed items can be retried. The batch as a whole is not one transaction: one account failing does not roll back the successful deletion of others.

Deletion cannot be undone. The system keeps a UID reservation record without any account data, so that a delayed write from an old session cannot recreate data and a deleted UID is not assigned to someone else. Separate device/IP blocks and global rate-limit counters are not removed with the account. Deleting a single account uses the same process.

## IP and device records

The account list shows the latest IP; the **Profile** page shows the registration IP, latest IP, current game connection IP and registration time. The **Security** page lists recent IPs, device IDs and any existing device fingerprints, and you can pick values to block there directly. The CSV export includes IP and time fields.

IPs come from the server connection or a trusted reverse proxy; only successful registrations and authenticated requests add to the readable history. Recent IPs and device IDs each keep at most 16 entries. Old data has only hashes, so historical IPs cannot be recovered; later logins fill the history in gradually. Old device hashes can still be used for blocking.

## Block rules

An account ban applies only to the specified UID. It does not spread to another account because that account used the same device, fingerprint or IP. To restrict a device or a network egress, create a separate device / IP block rule as described below.

In **Risk → Device and IP rules**, enter an IP or device ID, fill in a reason and an optional duration (such as `1h`, `7d`). Leave it empty for a permanent block. Exact IPv4 and IPv6 addresses are supported, and IPv4-mapped IPv6 addresses are normalized; CIDR ranges and wildcards are not supported.

Rules are stored in the database on their own and stay in effect after a restart and after the related accounts are deleted. Adding a rule revokes the tokens of known matching accounts and disconnects their sessions. Registration, password login, token verification, Combo ticket exchange and entering the game server all check blocks. An account whose known device is blocked cannot bypass the check by omitting the device ID. Expired rules stop taking effect, and an administrator can also lift a rule manually.

An IP block affects other players behind the same public egress. Device IDs are supplied by the client and can be changed; these restrictions are not unforgeable authentication of a physical device.

Confirmed public placeholder fingerprints such as `testdevicefp`, `asd9123cfa767` and `38d7ecd67b187`, as well as common empty values and all-zero IDs, take no part in device matching, registration identity limits or login rate limiting. Their known historical hashes are ignored too, and no new block rule can be created from these values or hashes; such rules left in the database are shown as invalid. Other device and IP rules remain in effect.

When authentication is refused, the `Auth` module logs at WARN level the entry point, the UID (`unknown` when not yet known before authentication), the source IP, the decision type (`account_ban` / `device_block` / `ip_block`), the matched scope (`uid` / `current` / `known_device`), the ID of the separate rule, the matched identity hash and the expiry time. The log contains no passwords, tokens or raw device IDs. A failed password check is not logged as an account ban.

This behaviour change needs no database change. Back up the program and configuration before deploying; in a split deployment, update both Dispatch and GameServer, then restart. Rolling back restores the original program and configuration, but the old version re-enables cross-account linked bans and placeholder fingerprint matching.

## Authentication behaviour after the upgrade

- Automatic account creation performs the same checks as the registration API: registration switch, device requirement, identity count limit and registration rate limit. The concurrent registration check and account creation are in the same critical section.
- Combo login accepts only valid tokens issued by this server. The path that created an `os_*` account from the client's external UID alone and logged it in without verification has been removed. Clients that relied on that path must first authenticate with an account on this server.
- A first-time user can no longer set the password of an account that has none; an administrator must set it. Automatic account creation also cannot skip an enabled email verification requirement; when email verification is required, submit a real email address through the official registration page.
- Ordinary device models, device names and app IDs are no longer treated as unique device identifiers.
- On startup the database adds new fields and tables automatically; no manual migration is needed. The changes take effect after updating the program and restarting.
- The player console (`/player/*`, `/console/*`), `/sr-tools` and `/sr-tools-export` check UID and password through one shared verifier. Accounts without a password are refused, a client under a login rate-limit block or an IP/device block is refused before the password is checked, every wrong password counts towards the login limit, and banned accounts are refused.
- `ServerOption.Auth.RequireEmailCodeForRegistration` (default `true`) requires mailbox proof **before allocating a UID** on every public registration route. Configure `Auth.Email.Enabled` and SMTP before rollout. On `/login-platform/register.html`, request an 8-digit code, then submit it on the same form within 10 minutes. The API uses `POST /account/register/email-code` (`email`), then `/account/register` with the returned `email_challenge` and the emailed `email_code`. A code is single use, bound to the mailbox, permits five guesses and is lost on restart. Resends wait one minute; the configured email volume limits always apply to sending codes. If mail fails no account is created. Game auto-creation cannot skip this step. To revert to the old public sign-up policy set this switch to `false`. Leave the separate global `RequireVerifiedEmailForLogin` unchanged to avoid locking out existing accounts.
- The native registration page signs into the player console after successful verification and registration. The console accepts a game username (exact match), email (case-insensitive) or UID. A successful sign-in records the device ID, last IP and login time in the existing account history; none of these authenticates a session on its own. Launcher website accounts and admin sessions remain separate.
- The browser uses an HttpOnly cookie limited to `/player`, HTTPS outside loopback and same-origin requests. “Stay signed in” keeps the cookie across browser restarts up to the existing two-hour server expiry; without it the cookie lasts only for the browser session. Logout, password changes and server restarts invalidate the session. The old saved password is removed when the console page opens. Beyond running permitted commands, `/player` provides offline-capable character/save inspection (`/player/profile`), a visual relic customizer and build workshop (`/player/gamedata`, `/player/craft-relic`, `/player/upgrade-avatar`), offline emergency unstuck to Herta Space Station (`/player/unstuck`), unlocked/unequipped gear cleanup (`/player/clean-inventory`), nickname/signature editing (`/player/update-profile`), self-service password rotation (`/player/password`), and sibling session revocation (`/player/revoke-sessions`). No manual database migration is needed; back up and roll back the matching Web and Common binaries and configuration, not the account database.
- **Currency War** in the player console reads the signed-in player’s run and season catalog (`POST /player/gridfight/status`, `POST /player/gridfight/catalog`). Edits use the player’s permitted `/grid` command. Administrators can use `/grid` with a target in Commands. The former admin GridFight read routes were removed.
- `/sr-tools-export` is now `POST` with a JSON body `{"username":"<uid>","password":"<password>"}`. The old `GET ?uid=&password=` form returns 405, so the password no longer ends up in URLs, proxy logs or browser history. Update any script or tool that downloaded the export with `GET`.

### Anti-abuse limits

The switches under `ServerOption.Auth.AntiAbuse` (`RateLimitEnabled`, `LimitRegistrationPerIdentity`, `LoginRateLimitEnabled`, `EmailRateLimitEnabled`; `RequireRegistrationIdentity` already was) are off by default, so a self-hosted server lets its players register and sign in without throttling. A public server turns the ones it needs on in `Config.json` or on the admin page under **Settings → antiabuse**; the limits, windows and block durations keep their values.

- **Existing installations keep their value.** `Config.json` is written back on startup, so a file created by an older version still has these switches on.
- **Rollback:** set the switches to `true` again; nothing else depends on them.

### Suspicion scoring and automated risk control

`ServerOption.Auth.RiskControl` scores every account on a `0–100` suspicion index (`low`, `medium`, `high`, `critical`) to detect batch-registered starter-account resellers on servers where players hold command permissions:

- **Review groups.** The Risk home page lists detected accounts by the device that matched repeated preparation, under the strongest stage present in each group. Operators can filter for possible handovers, repeated preparation, existing bulk restrictions or manual watches. An account under watch or restriction without a current device match gets its own entry. Whitelisted accounts and accounts with only shared identifiers do not enter the directory. Open a group to load its graph, then select a UID for individual evidence. Direct UID lookup also works for accounts outside a group.
- **Repeated preparation.** At least `max(3, DeviceSharedThreshold)` non-exempt accounts with the same recorded device must register within `IpBurstWindowMinutes` of the subject account and each request a bulk command within 20 minutes of its own registration. With `AutoRestrictBatchCommands` enabled (the default), reaching this stage and `RestrictBatchScore` (default 65) limits that account's bulk commands. Login and ordinary gameplay remain available.
- **Possible handover.** The account must additionally have multiple devices, multiple public network prefixes and a password change after its first bulk request. Automatic bans can only trigger within seven days of that request. New configurations disable `AutoBanEnabled` by default. Enabling it also requires `AutoBanScore` (default 85) before a ban. An optional device block (`AutoBlockDeviceOnCritical`, default off) requires an automatic ban on a device with at least eight known accounts, all banned and none exempt.
- **Upgrade review.** Existing configurations retain explicit settings. Operators can review and lift existing bans and restrictions in Risk. Whitelisted, developer and administrator accounts are exempt from automatic enforcement. Older records with missing timestamps support only the stages justified by their evidence.
- **Storage and rollback:** startup automatically creates the `AccountRisk` and `RiskAudit` tables. Setting `RiskControl.Enabled = false` disables automated enforcement immediately without altering account data; rolling back to an older binary leaves the two extra tables inert.

### DefaultPermissions

`ServerOption.DefaultPermissions` is added to every account on top of its role. Its built-in default is now empty; it used to be `["*"]`, which made every registered player an administrator (including `command.account` and `command.others`).

- **Existing installations keep their value.** `Config.json` is read and written back on startup, so a file created by an older version still contains `"DefaultPermissions": ["*"]` and still grants everything. On startup, and when the value is changed from the admin page, the server logs a warning if it contains `*` or any permission the built-in User role does not have (for example `command.*`, `command.account`, `command.others`).
- **Migration:** back up `Config.json`, set `"DefaultPermissions": []` (or only low-risk permissions), and give operators their privileges through `PermissionRoles` / account roles. Restart, or change it from the admin access page, which takes effect immediately.
- **Rollback:** restoring the backup, or setting `"DefaultPermissions": ["*"]` again, restores the old behaviour; the startup warning then reappears. Rolling the program back to an older version does not change an existing `Config.json`; a file first created by the new version keeps `[]` under the old program too.

## Reverse proxies and split deployments

`HttpServer.TrustedProxies` lists only the IPs of reverse proxies that connect directly to this service; the default is `127.0.0.1` and `::1`. Set to `[]`, forwarding headers are ignored completely. External proxies must be added explicitly; this can be changed in the admin panel under **Settings → Network** and takes effect after a restart.

Only `X-Forwarded-For` and `X-Forwarded-Proto` from trusted proxies are accepted, and at most the rightmost hop is processed. The reverse proxy must correctly overwrite or append the client's actual IP and must not pass through a single forwarded value forged by the client unchanged. With multiple proxy levels, the directly connected trusted proxy should supply the final client address.

When Dispatch and GameServer run separately, both must set the same non-empty `ServerOption.ServerConfig.ServerExchangeSecret`. GameServer includes the actual player `clientIp` in the `/validate_account_token` request, which is authenticated with the shared secret, and Dispatch uses it to check IP blocks. Cross-server queries and token exchange without a configured shared secret return 401. Update both sides together in a split deployment.

## Admin API

All of the following endpoints require an administrator Bearer session or `X-Admin-Session`.

| Method and path | Request / result |
|---|---|
| `POST /admin/api/accounts/bulk-delete` | `{"uids":[10001,10002],"confirm":"DELETE"}`; returns `deleted_uids`, `missing_uids`, `failed` |
| `GET /admin/api/identity-blocks` | Returns the block list, including type, value, reason, expiry time and whether the rule is valid |
| `POST /admin/api/identity-blocks` | `{"kind":"ip","value":"192.0.2.1","reason":"abuse","permanent":true}`; the device type is `device` |
| `POST /admin/api/identity-blocks` | Timed example: `{"kind":"device","value":"device-id","permanent":false,"duration":"7d"}` |
| `DELETE /admin/api/identity-blocks/{id}` | Lifts the given block; `id` is the rule ID returned by the list |
| `GET /admin/api/risk/groups` | Review group summaries and policy for the directory |
| `GET /admin/api/risk/groups/detail?key=…` | Selected group's members and evidence edges. URL-encode the group key. A missing or dissolved group returns HTTP 404 |
| `GET /admin/api/risk/audits` | Recent review and enforcement actions |
| `GET /admin/api/risk/graph` | Admin graph with evidence groups, member UIDs, stages, scores, policy, counters and audits |
| `GET /admin/api/risk` | Returns active risk policy, summary counters, scored account list, device/IP/subnet/name clusters and recent risk audits |
| `GET /admin/api/risk/accounts/{uid}` | Returns single-account suspicion breakdown, related peer accounts, IP history, device IDs and device keys |
| `POST /admin/api/risk/policy` | Updates `RiskControl` thresholds and toggles (for example `{"restrict_batch_score":65,"auto_ban_duration":"7d"}`) |
| `POST /admin/api/risk/accounts/{uid}/state` | Sets manual state (`0` auto, `1` whitelist, `2` watch) or `{"lift_restrictions":true,"unban":true}` |
| `POST /admin/api/risk/cluster-action` | Bulk cluster action (`ban`, `unban`, `whitelist`, `unrestrict`, or `delete` with `"confirm":"DELETE"`), with optional `block_device_key` |
| `POST /admin/api/risk/audits/clear` | Clears stored `RiskAudit` records |

To block an existing hash, send `identity_key` instead of `value`; the two cannot be given together. The API also validates the type, address format and duration; blocking the same normalized identifier again updates that rule.

For the isolated regression tests and browser test fixtures, see [Account security regression](../testing/auth-regression.md).
