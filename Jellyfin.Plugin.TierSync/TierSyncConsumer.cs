using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Events.Authentication;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;
using Novell.Directory.Ldap;

namespace Jellyfin.Plugin.TierSync;

/// <summary>
/// Jellyfin 12 replaced IPostLoginActions with the IEventConsumer&lt;T&gt;
/// system; AuthenticationResultEventArgs is published by
/// SessionManager.AuthenticateNewSession on every SUCCESSFUL login (all
/// clients, LDAP-Auth included), after the account exists.
///
/// Flow: look up the user's LDAP entry through the same authentik LDAP
/// outpost and bind account the LDAP-Auth plugin already uses (read from
/// its configuration by reflection — one secret, one source), read its
/// memberOf, and converge UserPolicy.AllowedTags / MaxParentalRating to
/// the tier. Admins and non-LDAP accounts are never touched. On any lookup
/// error the existing policy is kept and the failure is logged.
/// </summary>
public sealed class TierSyncConsumer : IEventConsumer<AuthenticationResultEventArgs>
{
    private const string LdapPluginTypeName = "Jellyfin.Plugin.LDAP_Auth.LdapPlugin";

    private readonly IUserManager _userManager;
    private readonly ILogger<TierSyncConsumer> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TierSyncConsumer"/> class.
    /// </summary>
    public TierSyncConsumer(IUserManager userManager, ILogger<TierSyncConsumer> logger)
    {
        _userManager = userManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task OnEvent(AuthenticationResultEventArgs eventArgs)
    {
        try
        {
            await SyncAsync(eventArgs).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // Chosen failure mode: a broken lookup never changes policy.
            _logger.LogWarning(e, "TierSync: lookup failed for {User}; keeping existing policy",
                eventArgs.User?.Name);
        }
    }

    private async Task SyncAsync(AuthenticationResultEventArgs eventArgs)
    {
        var dto = eventArgs.User;
        if (dto is null)
        {
            return;
        }

        var userId = dto.Id;

        var policy = dto.Policy;
        if (policy is null || policy.IsAdministrator)
        {
            return; // admins bypass content restrictions anyway
        }

        var cfg = Plugin.Instance.Configuration;
        if (!string.Equals(policy.AuthenticationProviderId, cfg.LdapAuthenticationProviderId,
                StringComparison.OrdinalIgnoreCase))
        {
            return; // local accounts (admin, Klops, Tim) stay hand-managed
        }

        var ldapCfg = GetLdapAuthConfiguration();
        if (ldapCfg is null)
        {
            _logger.LogWarning("TierSync: LDAP-Auth plugin configuration not found; keeping existing policy");
            return;
        }

        var tiers = LookupTiers(ldapCfg, dto.Name);
        if (tiers is null)
        {
            return; // lookup failed; policy kept (logged inside)
        }

        string[] wantTags;
        int? wantRating;
        string tier;
        if (tiers.Contains(cfg.AdultsGroup))
        {
            tier = "adults";
            wantTags = Array.Empty<string>();
            wantRating = null;
        }
        else if (tiers.Contains(cfg.TeensGroup))
        {
            tier = "teens";
            wantTags = SplitTags(cfg.TeensAllowedTags);
            wantRating = cfg.TeensMaxParentalRating < 0 ? null : cfg.TeensMaxParentalRating;
        }
        else if (tiers.Contains(cfg.KidsGroup))
        {
            tier = "kids";
            wantTags = SplitTags(cfg.KidsAllowedTags);
            wantRating = cfg.KidsMaxParentalRating < 0 ? null : cfg.KidsMaxParentalRating;
        }
        else
        {
            _logger.LogInformation("TierSync: {User} is in no tier group; policy untouched", dto.Name);
            return;
        }

        var wantSorted = wantTags.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToArray();
        var haveSorted = (policy.AllowedTags ?? Array.Empty<string>()).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToArray();
        var wantRatingNullable = wantRating;
        if (haveSorted.SequenceEqual(wantSorted) && policy.MaxParentalRating == wantRatingNullable)
        {
            return; // already converged; no save, no user-updated event churn
        }

        policy.AllowedTags = wantTags;
        policy.MaxParentalRating = wantRatingNullable;
        await _userManager.UpdatePolicyAsync(userId, policy).ConfigureAwait(false);
        _logger.LogInformation("TierSync: {User} -> {Tier} (tags={Tags} maxRating={Rating})",
            dto.Name, tier, wantTags.Length == 0 ? "*" : string.Join(",", wantTags),
            wantRatingNullable?.ToString() ?? "off");
    }

    private static string[] SplitTags(string csv)
        => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // ---- LDAP-Auth config reuse (reflection: no compile-time reference) ----

    private static object? GetLdapAuthConfiguration()
    {
        var pluginType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a =>
            {
                try
                {
                    return a.GetType(LdapPluginTypeName, throwOnError: false);
                }
                catch
                {
                    return null;
                }
            })
            .FirstOrDefault(t => t is not null);

        var instance = pluginType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        return instance?.GetType().GetProperty("Configuration")?.GetValue(instance);
    }

    private static string? GetStr(object cfg, string prop)
        => cfg.GetType().GetProperty(prop)?.GetValue(cfg) as string;

    private static int GetInt(object cfg, string prop, int fallback)
        => cfg.GetType().GetProperty(prop)?.GetValue(cfg) is int v ? v : fallback;

    private static bool GetBool(object cfg, string prop)
        => cfg.GetType().GetProperty(prop)?.GetValue(cfg) is true;

    // ---- authentik LDAP outpost: the login user's tier group membership ----

    private HashSet<string>? LookupTiers(object ldapCfg, string username)
    {
        var server = GetStr(ldapCfg, "LdapServer");
        var bindUser = GetStr(ldapCfg, "LdapBindUser");
        var bindPassword = GetStr(ldapCfg, "LdapBindPassword");
        var baseDn = GetStr(ldapCfg, "LdapBaseDn");
        if (string.IsNullOrEmpty(server) || string.IsNullOrEmpty(bindUser)
            || string.IsNullOrEmpty(baseDn))
        {
            _logger.LogWarning("TierSync: LDAP-Auth config incomplete (server/bind/baseDn)");
            return null;
        }

        // Same attribute set the LDAP-Auth search filter matches on.
        var name = Escape(username);
        var filter = $"(&(objectClass=user)(|(uid={name})(cn={name})(displayName={name})(mail={name})))";

        using var conn = new LdapConnection();
        if (GetBool(ldapCfg, "UseSsl"))
        {
            conn.SecureSocketLayer = true;
            if (GetBool(ldapCfg, "SkipSslVerify"))
            {
                conn.UserDefinedServerCertValidationDelegate += (_, _, _, _) => true; // = LDAP-Auth's SkipSslVerify
            }
        }

        conn.Connect(server, GetInt(ldapCfg, "LdapPort", 389));
        if (GetBool(ldapCfg, "UseStartTls"))
        {
            conn.StartTls();
        }

        conn.Bind(bindUser, bindPassword ?? string.Empty);

        var memberOf = new List<string>();
        var results = conn.Search(baseDn, LdapConnection.ScopeSub, filter, new[] { "memberOf" }, false);
        foreach (LdapEntry entry in results)
        {
            var attr = entry.GetAttribute("memberOf");
            if (attr is not null)
            {
                memberOf.AddRange(attr.StringValueArray);
            }
        }

        conn.Disconnect();

        // cn=<group>,ou=groups,... -> <group>, case-insensitive.
        var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dn in memberOf)
        {
            var trimmed = dn.Trim();
            if (trimmed.StartsWith("cn=", StringComparison.OrdinalIgnoreCase))
            {
                var comma = trimmed.IndexOf(',');
                groups.Add(comma < 0 ? trimmed[3..] : trimmed[3..comma]);
            }
        }

        return groups;
    }

    // RFC 4515 escaping for filter values.
    private static string Escape(string value)
    {
        var sb = new System.Text.StringBuilder(value.Length);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '*': sb.Append("\\*"); break;
                case '(': sb.Append("\\("); break;
                case ')': sb.Append("\\)"); break;
                case '\0': sb.Append("\\00"); break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }
}
