# Jellyfin plugin: Age Tier Sync

Applies an authentik **age-tier parental policy at login time**: on every
successful LDAP login the plugin reads the user's `memberOf` from the
authentik LDAP outpost and converges `UserPolicy.AllowedTags` +
`MaxParentalRating` to the tier (`kids` / `teens` / `adults`). It closes the
window between an account's first LDAP login and the next run of an
out-of-band converge script — such a script stays useful as the backstop for
group changes that happen while nobody logs in, and for auditing.

This is the homelab companion of the LDAP-Auth plugin: authentication stays
LDAP (native apps and Jellyseerr keep working); this plugin only enforces
content policy at login.

## Design facts (Jellyfin 12.4, verified against upstream source)

* `IPostLoginActions` is **gone** in Jellyfin 12; login hooks are
  `IEventConsumer<AuthenticationResultEventArgs>`, published by
  `SessionManager.AuthenticateNewSession` on every successful
  `AuthenticateByName` (all clients, LDAP-Auth provider included).
* The event's `UserDto.Policy` is fully populated (`AllowedTags`,
  `AuthenticationProviderId`, `IsAdministrator`) — the plugin reads it from
  the login itself, no extra fetch.
* Quick Connect completion does **not** publish that event — but the session
  it unlocks was itself opened by an AuthenticateByName login that did.
* Policies are written with `IUserManager.UpdatePolicyAsync` (full replace —
  the current policy is read from the login's `UserDto.Policy` and only the
  two tier fields are changed).
* LDAP connection settings (server, port, bind DN, bind password, base DN)
  are read live from the **LDAP-Auth plugin's** configuration by reflection,
  so the bind secret exists in exactly one place.
* Never touched: Jellyfin administrators, local-provider accounts, users in
  no tier group. On lookup errors the existing policy is kept (logged).
* Already-converged logins write nothing and log nothing.

## Configuration

No config page. Defaults live in code and mirror the tier spec; edit
`<plugin-dir>/config/config.xml` (generated on first run) and restart:

| Setting | Default | Meaning |
|---|---|---|
| `AdultsGroup` | `adults` | members of this group are unrestricted |
| `TeensGroup` / `TeensAllowedTags` / `TeensMaxParentalRating` | `teens` / `Kids,Family,Teens` / `13` | teens tier |
| `KidsGroup` / `KidsAllowedTags` / `KidsMaxParentalRating` | `kids` / `Kids,Family` / `10` | kids tier |
| `LdapAuthenticationProviderId` | LDAP-Auth provider id | only logins from this provider are synced |

Group names are authentik group names, exposed over LDAP as
`cn=<name>,ou=groups,...`. Tag matching in Jellyfin is case-insensitive.
`MaxParentalRating` of `-1` means no rating cap.

## Build

```bash
dotnet build -c Release        # net10.0 (Jellyfin 12)
```

CI (`.github/workflows/build.yaml`) builds on push; publishing a release
attaches `<plugin>_<version>.zip` plus checksums (jellyfin meta-plugins
reusable workflow, same as other klopstack plugins).

## Install

Unpack the release zip into the server's plugin root — on Jellyfin 12 that
is `<jellyfin-data>/data/plugins/<Name>_<version>/` — make sure the files
are owned by the user the server runs as, and restart. Or register a repo
manifest (the per-release `manifest.json` asset) under Dashboard → Plugins →
Repositories.

## Debug

The Jellyfin log shows a `TierSync: <user> -> kids (tags=Kids,Family
maxRating=10)` line per login that changes anything; lookup failures log
`keeping existing policy`.

## Status

Verified 2026-12-06/07 on Jellyfin 12.4: staged test server (live LDAP-Auth
config + live authentik outpost, throwaway directory user) — kids, teens,
adults and idempotent re-login all behaved as specified; then deployed to
the production server.
