using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.TierSync;

/// <summary>
/// Applies the authentik age-tier parental policy (AllowedTags /
/// MaxParentalRating) to Jellyfin accounts on every login, closing the gap
/// between an LDAP account's creation and the CasC converge scripts
/// (scripts/authentik/jellyfin_tiers.py) running.
/// Configuration defaults mirror inventory/data/authentik-apps.yaml
/// (`age_tiers.jellyfin`); the LDAP connection settings are read live from
/// the LDAP-Auth plugin, so the bind secret is stored exactly once.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>
{
    /// <summary>Gets the plugin instance (LDAP-Auth pattern).</summary>
    public static Plugin Instance { get; private set; } = null!;

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "Age Tier Sync";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("30a3dd1b-ad79-449f-bf7b-db3e21b17c18");

    /// <inheritdoc />
    public override string Description =>
        "Syncs AllowedTags / MaxParentalRating from authentik kids/teens/adults group membership at login.";
}
