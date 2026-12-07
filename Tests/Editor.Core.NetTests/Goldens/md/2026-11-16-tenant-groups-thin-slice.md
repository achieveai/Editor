# Plan: a tenant admin limits marketplaces per group (thin slice)

**Done when:** on a running LocalHost, the admin named in config makes a group, limits its
marketplaces, and a member's next sandbox mounts only those. The member sees why.

## Key dots

1. **Tenant from config.** `Tenant:Name` and `Tenant:AdminEmails`. No section = today's behaviour.
2. **Admin by email.** Whoever signs in through the identity provider with a listed email is an admin.
   Username-only sign-in never makes an admin.
3. **Groups in the database.** Admin creates groups and adds members. A built-in **Everyone** group holds the default.
4. **One resolver.** Effective policy = union of the user's groups. It also records which group granted what.
5. **One setting first: marketplaces.** Allowed list, plus "may add their own".
6. **Tenant settings page** for the admin, with a "what can this user do" lookup.
7. **Later slices** reuse the resolver: modes, egress keys, connectors, egress rules, workspace creation.

## Proof

- By hand first, in the Browser pane on LocalHost :5000, with two test users.
- Then integration tests for the resolver, the RPC gates and sandbox create.
- One E2E test for the admin page.

## Material risks

- **Running sandboxes keep old marketplaces** until they are recreated. The page says so.
- **Everyone starts as "allow all".** Other groups only matter once the admin narrows Everyone.
- **The email claim must be trustworthy.** Some providers let a user set their own email (Entra
  multi-tenant apps are the known case). Point sign-in at one organisation's issuer.

**Now / next:** all six steps built; fast lane and E2E lane green. In review as a PR.

---

## Reference

Labels: **existing** = in the code today. **proposed** = this plan. **unknown** = to check while building.

### Who does what

```mermaid
flowchart TB
  CFG["Config file<br/>names tenant + admin emails<br/>(proposed)"]
  PAGE["Tenant settings page<br/>admin edits groups<br/>(proposed)"]
  GRAIN["Tenant policy grain<br/>stores groups, answers<br/>'what may this user do'<br/>(proposed)"]
  VIS["Marketplace visibility<br/>'which marketplaces may this user see'<br/>(existing rule, gains the policy)"]
  PICK["Picker and save check<br/>(existing, catalog grain)"]
  SBX["Sandbox create and<br/>sub-agent templates<br/>(existing, gateway catalog)"]
  CFG --> PAGE
  PAGE --> GRAIN
  GRAIN --> VIS
  VIS --> PICK
  VIS --> SBX
```

Only the tenant policy grain and the page are new. Visibility is decided in two places today, both
by "is it linked to this user" (`MarketplaceScopes.IsVisible`):

- `SandboxGatewayCatalog.ReadScopedAsync`: used by sandbox create (`SandboxOwner.cs:546`), sub-agent
  templates (`MarketplaceSubAgentTemplates.cs:54`) and the picker when it lists everything.
- `SandboxCatalogGrain.ReadVisibleAsync`, explicit-alias branch (`SandboxCatalogGrain.cs:48-58`): used
  when the picker previews named marketplaces.

The policy joins that one rule, and both places call it. Sandbox create then keeps only what is
visible (`MarketplaceScopes.Resolve`), as today.

The config file feeds only the admin check, in the web host. The policy lives in the database and
is read through the grain, so the silo needs no tenant config.

### How a limit takes effect

```mermaid
flowchart TB
  A["Admin unticks 'team-tools'<br/>for group Contractors"] --> B["Policy saved"]
  B --> C["Member opens plugin picker:<br/>'team-tools' is gone"]
  B --> D["Member's next sandbox:<br/>'team-tools' not mounted"]
  B --> E["Member's running sandbox:<br/>unchanged until recreated"]
```

### Worked example (imagined)

- Everyone: allowed = `op` only. May add own = no.
- Engineering: allowed = `op`, `team-tools`. May add own = yes.
- Dana is in Engineering. Effective: `op` (Everyone), `team-tools` (Engineering), add own (Engineering).
- Sam is in no group. Effective: `op` only. `Marketplaces.Put` answers 403 `not_permitted`.
- Admin lookup for Sam shows: "team-tools: not granted. Granted by: Engineering."

### Policy rules

- **Union.** A user has a grant if any of their groups has it. No group-level deny. (Your decision.)
- **Everyone** contains every user. It cannot be deleted. It starts as "all marketplaces, may add own".
- **"All marketplaces" is a wildcard**, not a list. A marketplace added later is allowed at once.
- **No `Tenant` section, or an untouched Everyone = no filtering.** Behaviour is exactly today's.
- **Shared chats** use the workspace owner's policy. (Your decision; existing behaviour.)
- **"May add own" off:** `Marketplaces.Put` (scope `mine`) is refused. Existing personal links stay
  in the database but leave the catalog, so they stop mounting. Turning it back on restores them.
- **Admins** also pass the existing marketplace `Managers` gate. The `Managers` list keeps working.
- **Admin check.** The email comes from the provider's `email` claim at sign-in and rides on the
  sign-in cookie (`awb:email`), not the user row. It is compared to `Tenant:AdminEmails` ignoring
  case, on each admin call. If the provider sends `email_verified: false`, the email is dropped.
  Removing an email from config removes the admin on their next call. Adding one needs a fresh
  sign-in. Sign-in already asks for the `email` scope (existing).
- **Why not the user row (found in step 1):** a username sign-in with the same name lands on the
  same user row. Seen by hand: provider sign-in and username sign-in as `fakeuser` got one user id.
  An email saved on the row would have made the username sign-in an admin.
- **Changed from the earlier answer:** this replaces "username with a startup guard". No guard is
  needed, because a username-only sign-in carries no email.

### How to build it

Each step ends runnable. Hand-testing starts at step 3.

1. **Config and admin email. (Built, hand-tested 2026-11-18.)** `TenantOptions` (`Name`,
   `AdminEmails`) with `ValidateOnStart`. The OIDC sign-in puts the email on the cookie.
   `TenantAccess.IsAdmin` / `RequireAdmin`. `Tenant.Get` returns `{configured, name, isAdmin}` for
   the caller; the client asks it on boot. Changed from the plan: no `Users.Email` migration and no
   welcome-frame field (the RPC library stays tenant-free).
   **Done:** by hand on LocalHost :5080 — provider sign-in → `isAdmin: true` (config in other
   letter case); username sign-in, same user id → `isAdmin: false`; a bad email stops startup.
2. **Tables and grain. (Built 2026-11-18.)** Migration `AddTenantGroups`: `TenantGroups` (one policy
   per group as JSON, so later settings add fields, not tables) and `TenantGroupMembers` (cascade on
   group or user delete). Everyone's row id is the tenant id and appears only once its policy is
   saved. `ITenantPolicyGrain`, keyed by tenant id: `ListGroups`, `PutGroup`, `DeleteGroup`,
   `SetMembers` (by username), `GetEffective`. The pure union rule is `TenantPolicyResolver`.
   **Done:** 5 resolver unit tests and 4 grain tests on the migrated schema pass; a revert-proof
   (membership lookup broken) turned 2 grain tests red.
3. **Admin RPC. (Built, hand-tested 2026-11-18.)** `Tenant.ListGroups`, `Tenant.PutGroup`,
   `Tenant.DeleteGroup`, `Tenant.SetMembers`, `Tenant.EffectiveFor` (by username; the grain gained
   `GetEffectiveForUsernameAsync`). Each starts with `TenantAccess.RequireAdmin(ctx)`. A group on the wire
   has `allMarketplaces` (the wildcard) beside `marketplaces`, so "all" and "none" never hinge on null.
   Status: 404 `group_not_found` / `user_not_found`; 409 `group_name_taken` / `everyone_is_fixed`; 400 the rest.
   **Done:** by hand on LocalHost :5080 — username sign-ins (`fakeuser`, `dana`) got 403 `not_tenant_admin`
   on all five; the provider-signed admin ran the worked example (Everyone = `op`, Engineering =
   `op` + `team-tools` + add own, Dana a member) and `EffectiveFor` gave Dana and `fakeuser` exactly the
   example's grants and sources. Name clash, unknown user, Everyone delete and bad args were refused.
4. **Enforce marketplaces.** Extend the visibility rule (`MarketplaceScopes.IsVisible` / `Scope`) to
   take the owner's allowed set. Feed it in both places: `SandboxGatewayCatalog.ReadScopedAsync` and
   the explicit-alias branch of `SandboxCatalogGrain.ReadVisibleAsync`. Gate `Marketplaces.Put`
   (scope `mine`) on "may add own".
   **Done:** by hand, a limited user's picker and next sandbox show only allowed marketplaces, and
   asking for a disallowed marketplace by name returns nothing.
   **Built 2026-11-18.** `MarketplaceVisibility` (links + `EffectivePolicy`) is the one rule; both places read the
   owner's policy through `IMarketplacePolicy` (silo: the tenant policy grain). A failed policy read gives no catalog,
   never a wider one. Hidden links also leave the scoped catalog's link list. `Marketplaces.Put` (mine) answers 403
   `not_permitted`; `Marketplaces.List` sends `canAdd`, and the dialog hides Mine's add form and says why. Tenant
   admins pass the `Managers` gate. By hand on :5080 (Everyone = `sandbox-plugins`, add own off): catalog = only
   `sandbox-plugins`; naming `superpowers` + `demo` returns nothing; joining an all-marketplaces group shows all 6;
   leaving narrows again; Put 403; a new chat's sandbox sent `["sandbox-plugins"]`.
5. **Tenant settings page.** Header ⋯ › Tenant settings, shown to admins only. Groups list, members
   by username, marketplace ticks, "may add own", and the user lookup. New sub-controls bind their
   own view models (ADR-0014). The Marketplaces dialog hides "add" when not permitted.
   **Done:** the scenario in "Done when" passes by hand in the Browser pane.
   **Built 2026-11-18, ahead of step 4 (Gautam's call).** `TenantSettingsDialogView` (binds
   `TenantSettingsDialogViewModel`), `TenantGroupRowView` (`TenantGroupRow`), `TenantLookupView`
   (`TenantLookupViewModel`); ticks reuse `MarketplaceChoiceView` over `Marketplaces.Catalog`. Members are a
   comma-separated username field. Smoke by hand: entry shows for the admin, the catalog's 6 marketplaces
   tick, a group saves with a member, the lookup names its source group, delete asks first. Not yet: the
   Marketplaces dialog hiding "add" (needs step 4's rule).
6. **Tests after the hand pass.** Integration tests for steps 1–4, including revert-proof checks
   and a preview that names a disallowed marketplace.
   One E2E for step 5 using `data-test` selectors. Document the flag in `CLAUDE.md`.
   **Done:** fast lane and E2E lane green.
   **Built 2026-11-18.** `MarketplaceVisibilityTests` (5), two new `SandboxGatewayCatalogTests` (policy narrows; unreadable
   policy gives no catalog), `TenantPolicyApiTests` (admin gate, worked example + refusals, limited user: picker, preview
   by name, Put 403, sandbox create, join/leave a group), a client test for `canAdd: false`, and
   `TenantSettingsE2ETests` (admin by provider sign-in makes a group, lookup names it, delete asks first; a username
   account has no entry). Revert-proofs went red: visibility rule ignoring the allowed list (4 tests), `Put` gate off,
   username treated as an admin email. Fast lane 3,846/3,846; E2E lane 142/142.
7. **Review round 1 (PR #152).** A wildcard group no longer hides a link another group grants by alias. A host without
   admin emails applies no saved group (silo policy read and the web `Marketplaces.Put` gate), rows kept. The dialog's
   ticks come from the admin-only `Tenant.Marketplaces` (operator and shared aliases before any policy), since the admin's
   own catalog follows their own groups. The dialog refuses Close while a save waits, ignores replies from an earlier
   session, says "not confirmed" for a lost member write and re-reads, keeps members a lost group save never sent,
   counts case duplicates once, moves focus through Delete / Keep / confirm, and returns focus to the header ⋯ button.
8. **Review round 2 (PR #152).** A draft (members a lost or refused save left to show again) belongs to the group it was
   typed for: choosing another group or starting a new save drops it; choosing the open group again keeps it. A lost
   create keeps the New group form (name and members) and says it is not confirmed; a retry that finds the name taken
   says the group may already exist, and nothing is sent to it. The focus moves are client unit tests too, and the
   tenant-settings E2E now runs in CI beside the audio E2E. `Tenant.Marketplaces` drops a shared marketplace deleted
   during a stall, as the catalog does.

### Not in this slice

- Modes, egress keys, connectors, egress rules, workspace-creation permissions.
- A second tenant, tenant filters on queries, per-tenant unique usernames (ADR-0015 follow-ups).
- Groups synced from an identity provider.
- Caching. The policy is read from the database on each check.

### Unknown, to check while building

- Which claim the production provider (Entra, via the shared app) sends as the email, and whether it
  sends `email_verified`. Entra often sends `preferred_username` (the sign-in address) and no `email`.

- How the client learns a policy changed while it is open (push on a topic, or re-read on dialog open).

### Evidence behind this plan

Research round 1: `.claude/scratchpad/conversation_memories/tenant-admin-permissions/findings-round-1.md`.
Vendor docs, a code map and a paper walkthrough. Nothing was prototyped.
