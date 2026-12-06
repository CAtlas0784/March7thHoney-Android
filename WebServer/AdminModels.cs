namespace March7thHoney.WebServer;

// Response payloads for the admin console beyond the account basics in WebModels.cs. Property names are the
// exact JSON keys (snake_case, unchanged by the camelCase policy) so the page can consume them directly.

// GET /admin/api/session
public sealed record AdminSessionData(
    long expires_at, string server_name, string version, string language, int active_sessions);

// GET /admin/api/sessions — every live connection, with or without a logged-in player
public sealed record SessionInfo(
    int uid, string nickname, int level, int world_level, string endpoint, string state, long conversation_id,
    int plane_id, int floor_id, int entry_id, bool in_battle, bool in_raid, string language, List<int> lineup,
    long last_active, bool has_player);

public sealed record SessionsData(List<SessionInfo> sessions, int count, int active);

public sealed record KickAllData(int kicked);

// GET /admin/api/players/{uid}
public sealed record AvatarBrief(
    int id, int level, int promotion, int rank,
    int path_id = 0, string name = "", int talent_count = 0,
    int equip_id = 0, string equip_name = "", int equip_level = 0, int equip_rank = 0,
    int relic_count = 0, bool in_lineup = false);

public sealed record PlayerEquipmentBrief(
    int unique_id, int item_id, string name, int level, int promotion, int rank, int equip_avatar, bool locked);

public sealed record PlayerRelicSubBrief(int id, string prop, int count, int step);

public sealed record PlayerRelicBrief(
    int unique_id, int item_id, string name, int set_id, int slot, int level,
    int main_affix, string main_prop, List<PlayerRelicSubBrief> subs,
    int equip_avatar, bool locked, bool discarded);

public sealed record PlayerMaterialBrief(int item_id, string name, int count);

public sealed record PlayerDetailData(
    int uid, bool exists, bool online, string name, string signature, int level, int exp, int world_level,
    int scoin, int hcoin, int mcoin, int stamina, double stamina_reserve, int head_icon, int plane_id, int floor_id,
    int entry_id, long last_active, long month_card_expire, int fake_time_date, int avatar_count,
    List<AvatarBrief> avatars, List<int> lineup, int finished_main_missions, int running_main_missions,
    int mail_count, int material_count, int equipment_count, int relic_count, bool in_battle, bool in_raid,
    string language,
    List<PlayerEquipmentBrief>? equipment_items = null,
    List<PlayerRelicBrief>? relic_items = null,
    List<PlayerMaterialBrief>? material_items = null,
    List<int>? running_main_mission_ids = null,
    List<int>? running_sub_mission_ids = null,
    GridFightRunData? gridfight_run = null,
    string tags = "",
    string admin_note = "");

public sealed record PlayerGmActionData(
    int uid, string action, bool online, string channel, string message);

// Mail
public sealed record MailAttachmentBrief(
    int item_id, int count, int level, int rank, int promotion, int talent_level);

public sealed record MailboxEntry(
    int mail_id, string sender, string title, string content, bool is_read, bool is_star, long send_time,
    long expire_time, int template_id, List<MailAttachmentBrief> attachments);

public sealed record MailboxData(int uid, List<MailboxEntry> mails, int count, bool online);

public sealed record MailSendData(int sent, int failed, List<string> errors, List<int> recipients);

// Announcements
public sealed record AnnounceSendData(int sent, long duration_seconds, long frequency_seconds);

public sealed record AnnounceConfigData(
    bool enabled, string content, string duration, string frequency, long duration_seconds,
    long frequency_seconds);

// Commands & structured builder
public sealed record CommandParamSlotDto(
    string name, bool optional, bool rest, string handbook_section, List<string> choices);

public sealed record CommandSignatureDto(
    string prefix, string raw_usage, List<CommandParamSlotDto> parameters);

public sealed record CommandCatalogItem(
    string name, string description, string usage, string permission, List<string> aliases,
    List<string> subcommands, string category = "", List<CommandSignatureDto>? signatures = null);

public sealed record CommandCatalogData(List<CommandCatalogItem> commands, int count);

public sealed record BatchCommandItemResult(int uid, string nickname, bool ok, string output);

public sealed record BatchCommandExecData(
    int total, int succeeded, int failed, List<BatchCommandItemResult> results);

// Admin Handbook & live GameData search
public sealed record AdminHandbookEntryDto(int id, string name, string detail);

public sealed record AdminHandbookSectionMeta(string id, string title, int count);

public sealed record AdminHandbookCatalogData(
    string section, string language, int total, List<AdminHandbookSectionMeta> sections,
    List<AdminHandbookEntryDto> entries);

// Settings
public sealed record AdminSettingField(
    string key, string group, string type, string value, bool restart, List<string>? options, bool configured);

public sealed record SettingsData(List<AdminSettingField> fields);

public sealed record SettingsApplyData(
    int applied, List<string> errors, bool restart_required, bool persisted, List<AdminSettingField> fields);

// Hotfix
public sealed record HotfixEntry(
    string version, string asset_bundle_url, string ex_asset_bundle_url, string ex_resource_url, string lua_url,
    string ifix_url);

public sealed record HotfixData(
    string region, bool send_hotfix, bool fetch_remote, List<HotfixEntry> entries, List<string> regions);

// Logs
public sealed record LogEntry(long seq, long time, string module, string level, string message);

public sealed record LogsData(List<LogEntry> entries, long latest_seq, long oldest_seq, int buffered, bool truncated);

public sealed record LogFileInfo(string name, long size, long modified, bool active);

public sealed record LogFilesData(List<LogFileInfo> files, string directory);

// Maintenance
public sealed record MaintenanceData(
    int uid_count, int dirty_uids, long last_save, string db_type, string db_name, long db_size,
    int rate_limit_entries, int blocked_entries, long server_time, string version, string os, int processors,
    double process_memory_mb, double machine_total_mb, double machine_available_mb, long uptime_seconds,
    int threads, int connections, int admin_sessions, List<string> handbook_languages,
    int gc_collections, double gc_heap_mb);

public sealed record SaveDatabaseData(bool saved, double seconds, int flushed);

public sealed record ReloadData(string target, string message);

public sealed record RateLimitEntry(
    string key, string action, int count, long window_start, long blocked_until, long updated_at);

public sealed record RateLimitData(List<RateLimitEntry> entries, int count, int blocked, long server_time);

public sealed record ClearedData(int cleared);

public sealed record AdminKeyRotateData(string admin_key, int revoked_sessions);

// Risk control & anti-reseller center
public sealed record RiskPolicyDto(
    bool enabled, bool auto_restrict_batch, int restrict_batch_score,
    bool auto_ban_enabled, int auto_ban_score, string auto_ban_duration,
    bool auto_block_device_on_critical, int device_shared_threshold,
    int ip_burst_window_minutes, int ip_burst_threshold);

public sealed record RiskOverviewStats(
    int critical_count, int high_count, int medium_count, int restricted_count,
    int whitelisted_count, int cluster_count, int recent_24h_registrations, int auto_actions_count);

public sealed record RiskFactorDto(string code, int points, string detail);

public sealed record RiskAccountItem(
    int uid, string username, string email, string nickname, int level, bool online,
    bool banned, string ban_reason, long created_at, long last_seen_at,
    string registration_ip, string last_ip, int device_count,
    int score, string risk_level, int manual_state, string manual_note,
    bool batch_restricted, string last_auto_action, long last_auto_action_at,
    int total_commands, int batch_commands, int failed_logins, int password_changes,
    long first_batch_at, long password_change_at, string evidence_stage, int prepared_on_device, string? preparation_device, int max_device_peers, int reg_ip_burst_peers, int related_count,
    List<RiskFactorDto> factors);

public sealed record RiskClusterDto(
    string cluster_id, string kind, string label, string raw_value, string identity_key,
    int account_count, int online_count, int banned_count, int max_score,
    long earliest_created_at, long latest_created_at, List<int> uids);

public sealed record RiskAuditDto(
    int id, int target_uid, string username, int score, string action, string source, string summary, long created_at);

public sealed record RiskGraphNode(int uid, int score, string evidence_stage);

public sealed record RiskReviewGroup(
    string key, string label, string category, int member_count, int max_score, long latest_registration);

public sealed record RiskGroupDirectory(RiskPolicyDto policy, List<RiskReviewGroup> groups);
public sealed record RiskGroupSource(string kind, string value, List<int> uids);
public sealed record RiskGroupDetail(RiskReviewGroup group, List<RiskGraphNode> nodes, List<RiskGroupSource> sources);
public sealed record RiskAuditList(List<RiskAuditDto> audits);

public sealed record RiskGraphData(
    RiskPolicyDto policy, RiskOverviewStats stats, List<RiskGraphNode> nodes,
    List<RiskClusterDto> clusters, List<RiskAuditDto> audits);

public sealed record RiskDashboardData(
    RiskPolicyDto policy, RiskOverviewStats stats, List<RiskAccountItem> accounts,
    List<RiskClusterDto> clusters, List<RiskAuditDto> audits);

public sealed record RiskAccountDetailData(
    RiskAccountItem account, List<RiskAccountItem> related_accounts,
    List<string> ip_addresses, List<string> device_ids, List<string> device_keys, string? review_group);

public sealed record RiskClusterActionResult(
    string action, int affected, int deleted, int device_blocked, List<int> affected_uids, List<AccountDeleteFailure> failed);

public sealed record RiskRuleDto(
    string id, string group_id, string name, bool enabled, int window_minutes,
    int alert_threshold, int auto_threshold, string auto_action, int auto_duration_hours,
    int extra_param, long updated_at);

public sealed record RiskRulesData(RiskPolicyDto policy, List<RiskRuleDto> rules);

public sealed record RiskObservationDto(long timestamp, int count, string actor, string ip);

public sealed record RiskCaseDto(
    int id, string rule_id, string severity, string status, string primary_type, string primary_value,
    string summary, int hit_count, int window_minutes, List<int> involved_uids, List<string> evidence_values,
    List<RiskObservationDto> recent_observations, int trigger_uid, string trigger_ip, string auto_action,
    long created_at, long updated_at, long handled_at, string handle_decision, string handle_note);

public sealed record RiskCasesData(int open_count, List<RiskCaseDto> cases, List<RiskRuleDto> rules);

public sealed record RiskAllowDto(
    int id, string target_type, string target_value, string label, string reason, long created_at);

public sealed record RiskAllowlistData(List<RiskAllowDto> items);

public sealed record RiskEventDto(
    int id, long timestamp, string source, int uid, string username, string ip, string subnet,
    string device_key, string device_label, bool verified, string result, string detail);

public sealed record RiskEventsData(List<RiskEventDto> events);

public sealed record RiskEntityTargetDto(
    string type, string value, string label, int uid, bool banned, bool whitelisted);

public sealed record RiskEntityDeviceDto(
    string device_key, string display_value, string platform, int account_count, bool blocked, long last_seen_at);

public sealed record RiskEntityIpPeerDto(
    int uid, string username, string ip, int shared_account_count, bool banned, int score);

public sealed record RiskEntityPeerAccountDto(
    int uid, string username, string nickname, bool online, bool banned, bool whitelisted, int score);

public sealed record RiskEntityGraphData(
    RiskEntityTargetDto primary,
    List<RiskEntityPeerAccountDto> same_device_accounts,
    List<RiskEntityDeviceDto> associated_devices,
    List<RiskEntityIpPeerDto> same_ip_accounts,
    List<RiskEventDto> recent_events);

public sealed record RiskEnforceTargetDto(string type, string value);

public sealed record RiskEnforceResult(
    string action, int affected_accounts, int affected_blocks, int kicked_sessions);
