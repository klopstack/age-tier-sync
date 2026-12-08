using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.TierSync;

/// <summary>
/// Plugin configuration (config/config.xml next to the dll; defaults match
/// inventory/data/authentik-apps.yaml age_tiers.jellyfin). Group names are
/// authentik tier groups, exposed over LDAP as cn=&lt;name&gt;,ou=groups.
/// MaxParentalRating: -1 means no rating cap.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets authentik group whose members are unrestricted.</summary>
    public string AdultsGroup { get; set; } = "adults";

    /// <summary>Gets or sets teens tier group name.</summary>
    public string TeensGroup { get; set; } = "teens";

    /// <summary>Gets or sets comma-separated tags teens may see.</summary>
    public string TeensAllowedTags { get; set; } = "Kids,Family,Teens";

    /// <summary>Gets or sets teens maximum parental rating (-1 = off).</summary>
    public int TeensMaxParentalRating { get; set; } = 13;

    /// <summary>Gets or sets kids tier group name.</summary>
    public string KidsGroup { get; set; } = "kids";

    /// <summary>Gets or sets comma-separated tags kids may see.</summary>
    public string KidsAllowedTags { get; set; } = "Kids,Family";

    /// <summary>Gets or sets kids maximum parental rating (-1 = off).</summary>
    public int KidsMaxParentalRating { get; set; } = 10;

    /// <summary>
    /// Gets or sets the authentication provider id whose logins are synced.
    /// The LDAP-Auth provider by default; local (default provider) accounts
    /// are never touched.
    /// </summary>
    public string LdapAuthenticationProviderId { get; set; } =
        "Jellyfin.Plugin.LDAP_Auth.LdapAuthenticationProviderPlugin";
}
