# Plan: a Mini App reads live data with the signed-in viewer's own egress key

**Done when:** on agentos.botnics.com, Sumit Daily Practice Report shows live 27 Nov numbers for
Gautam, using Gautam's ClickHouse key. A second signed-in account opens it from a share code. That
account gets the data with its own key, or a clear "add a key for this host" message. A signed-out
browser gets the sign-in page. Deleting a key stops the next request.

## Key dots

1. **Sign-in always.** Opening any app, private or shared, needs an AWB sign-in. This already holds
   for launch and share pages; the plan keeps it and adds a test.
2. **The app declares hosts, not keys.** `mini-web-app.json` gains
   `"egressKeys": [{"host": "…", "port": 443}]`. It never names a key or a secret.
3. **Private = the owner's key.** The owner opens their own app in its own sandbox. That sandbox has
   the workspace files, and the owner's key for the declared hosts only. Nobody else can open it.
4. **Shared = the viewer's key, app folder only.** A share-code recipient runs the app package in
   their own sandbox. It sees only the app folder and uses only the recipient's key, never the
   publisher's. This is the existing share-code mode from PR #136, extended past Email Pulse.
5. **Checked on every call.** The gateway asks AWB for the key on each request. AWB checks the
   viewer, the live sandbox, exactly one key of the viewer's for that host:port, and the operator's
   allowlist. Two matching keys is refused, never guessed. Nothing is cached, so a deleted key stops
   the next call.
6. **The agent tests the real path.** `TestMiniAppRequest` runs a keyed app in the owner's private
   runtime, so the agent sees the real answer and never fakes data around a 403. It does so only on
   the owner's own turn in a chat with no shares (`keyed_app_owner_only` otherwise), so a recipient's
   message can never run the owner's key. Browser-debug previews follow the same rule and run in the
   owner's keyed sandbox; each browser action checks it again, and a share revokes an open preview.

## Your decision

- **Reads only (GET/HEAD) for now?** Recommended: yes. ClickHouse over GET is read-only. Writes with
  a key need the tool-approval gate, which an app request has no card for. Safe default: reads only.

## Proof

- Hand test on LocalHost :5000 with two accounts and a custom-header key. Then on agentos with
  ClickHouse.
- P0/P1 integration tests in `Web.IntegrationTests`, written after the hand test passes. One for each
  line in "Who is refused".

## Material risks

- **Shared silo, deploy order.** The AgentOS web tiers and lmstreaming-01 share the published AWB
  silo. Both the silo and the web tier change the token-webhook contract, so ship the web tier first
  or both together. If they don't match, calls fail closed: the app gets a 403, and no key leaks.
- **Share packages hold only the app folder.** The Sumit app imports
  `.claude/skills/…/lib` from the workspace. As a private app that works. As a share, the code must be
  copied into the app folder. The Builder prompt will say so.
- **One sandbox per keyed app and viewer.** Gateway idle eviction frees them. Watch the count.

**Now / next:** shipped as PR #207 (one PR).

## Reference

The diagrams below go in reading order. Each one answers one question.

### 1. Why the Sumit report fails today

```mermaid
flowchart TB
    A["Agent's chat sandbox<br/>has your ClickHouse key"] -->|"GET ClickHouse"| OK["200: data"]
    B["Workspace apps sandbox<br/>shared by every app in the project<br/>gets NO keys, by design"] -->|"GET ClickHouse"| NO["403: blocked by egress policy"]
    NO --> UI["Report shows<br/>'Live ClickHouse access is blocked'"]
```

The agent's test calls worked because they ran in its own sandbox. The app runs in the shared apps
sandbox, and AWB never gives that sandbox anyone's keys (`SandboxOwner.cs`,
`EgressTokenAuthority.cs`). That rule stays. Keyed apps move to their own sandboxes instead.

### 2. After: which sandbox runs the app?

```mermaid
flowchart TB
    O["Someone opens an app"] --> S{"Signed in to AWB?"}
    S -->|"no"| L["Sign-in page"]
    S -->|"yes"| K{"Manifest declares<br/>egressKeys?"}
    K -->|"no"| T["Shared apps sandbox<br/>as today, no keys"]
    K -->|"yes"| W{"Who is it?"}
    W -->|"project owner"| P["Private sandbox<br/>owner + project + app<br/>project files, owner's key"]
    W -->|"share-code recipient"| R["Share sandbox<br/>recipient + share<br/>app folder only, recipient's key"]
    W -->|"anyone else"| N["404: not found"]
```

Apps without `egressKeys` change nothing. Only apps that ask for keys get a sandbox of their own.

### 3. What each sandbox can reach

```mermaid
flowchart LR
    subgraph PR["Private sandbox, the owner"]
        P1["Project files: read and write"]
        P2["Owner's key: declared hosts only, GET/HEAD"]
    end
    subgraph SH["Share sandbox, one per recipient"]
        S1["App folder copy only"]
        S2["Recipient's own key: declared hosts only, GET/HEAD"]
        S3["Recipient's own app state"]
    end
    subgraph AP["Shared apps sandbox, unchanged"]
        A1["Project files"]
        A2["No keys at all"]
    end
```

The publisher's files and keys never enter a share sandbox. One recipient's state never reaches
another recipient.

### 4. One private call, step by step

```mermaid
sequenceDiagram
    participant U as You (browser)
    participant W as AWB web tier
    participant S as AWB silo
    participant G as Gateway sandbox (app.py)
    participant X as Gateway egress proxy
    participant C as ClickHouse
    U->>W: open Sumit report (signed in)
    W->>S: owner? start private sandbox
    S->>G: run app.py for /api/report
    G->>X: GET lmstreaming-10:443/?query=...
    X->>S: token webhook (rule app-egress-0)
    S-->>X: allow, your key id, no caching
    X->>W: inject headers for that key id
    W-->>X: key headers (never sent to the app)
    X->>C: GET with key headers
    C-->>G: 200 rows
    G-->>U: report with live data
```

The key's value travels only from AWB to the proxy. The app, its sandbox and your browser never see
it.

### 5. A share-code recipient, step by step

```mermaid
sequenceDiagram
    participant R as Recipient (browser)
    participant W as AWB web tier
    participant S as AWB silo
    participant X as Gateway egress proxy
    R->>W: open share link
    W-->>R: sign in first
    R->>W: install, accepting 'uses your own key for lmstreaming-10:443'
    W->>S: start share sandbox (app folder only)
    S->>X: app calls GET lmstreaming-10:443
    X->>S: token webhook
    alt recipient has one matching key
        S-->>X: allow with the recipient's key id
        X-->>R: live data, the recipient's access
    else no key, or two matching keys
        S-->>X: deny (key_not_found / key_ambiguous)
        X-->>R: app shows 'Add an egress key for lmstreaming-10:443'
    end
```

The publisher's key is never looked up on this path. The lookup only searches the recipient's keys.

### 6. The check AWB runs on every key request

```mermaid
flowchart TB
    Q["Token webhook from the proxy"] --> A{"Secret valid, and the sandbox<br/>is the live one for this app?"}
    A -->|"no"| U["401"]
    A -->|"yes"| V["Viewer = private owner<br/>or share recipient"]
    V --> R{"App deny rules pass?"}
    R -->|"no"| D0["Deny: app_request_not_permitted"]
    R -->|"yes"| K{"Viewer's keys for<br/>this exact host:port"}
    K -->|"none"| D1["Deny: key_not_found"]
    K -->|"two or more"| D2["Deny: key_ambiguous"]
    K -->|"exactly one"| P{"Operator allowlist?"}
    P -->|"no"| D3["Deny: key_not_permitted"]
    P -->|"yes"| OK["Allow, per request<br/>with that key id"]
```

The method is checked before this: the sandbox's only allow rules are GET/HEAD to the declared hosts.
A POST never reaches the webhook. The gateway caches no verdict (`cacheTtlSeconds: 0`), so deleting
a key or a share takes effect on the next call. An OAuth key's minted access token is still reused by
the web minter until it expires, as for every egress key; only the gateway-side cache is off. An
owner or recipient whose tenant policy cannot be read gets 503 and no header.

### 7. Build order

```mermaid
flowchart TB
    M["1. Manifest field egressKeys"] --> RU["3. Rules per declared host"]
    K["2. Per-user key read"] --> T["6. Token check + web-tier injection"]
    RU --> PV["4. Private sandbox per app"]
    RU --> SH["5. Share policy EgressKeys"]
    PV --> T
    SH --> T
    T --> AG["7. Agent test path + Builder prompt"]
    AG --> HT["8. Republish + hand test on agentos"]
```

Steps 1 and 2 have no dependencies. The first thin slice that runs end to end is steps 1, 2, 3, 4
and 6 for the private path only. Hand testing on LocalHost starts there, before the share work.

### Earlier design this follows

`.claude/scratchpad/conversation_memories/mini-app-viewer-egress/plan.md` (approved, shipped in
PR #136 as main c613166e) set three modes:

- **Private:** owner only, owner's connection.
- **Share code:** a sandbox per recipient, package only, recipient's connection and state.
- **Share my data:** deferred.

Both shipped modes allow only Email Pulse's Graph reads today. This plan adds egress keys as a second
credential kind to those same two modes. It adds no new mode.

### Who is refused

- **Signed out:** redirected to sign-in, as today.
- **Not the owner, opening the private app:** 404, as for Email Pulse today.
- **Share sandbox asking for the publisher's key:** impossible by construction; the lookup is keyed
  by recipient. A test proves it with a publisher key present and no recipient key.
- **Two of the viewer's keys match one host:port:** `key_ambiguous`; the app shows the message.
  (A second own key for one host and port is now refused at create, `key_host_taken`.)
- **A project on a tenant gateway app or an outpost:** the keyed app does not start (409
  `keyed_app_tenant_gateway` / `not_on_outpost`). Installed share copies still run on the hosted
  deployment app.
- **A recipient's message in a shared chat asking the agent to test the app:** `TestMiniAppRequest`
  refuses keyed apps unless the owner's own turn started the run and the chat has no shares.
- **Key deleted, or outside the operator's allowlist:** `key_not_found` / `key_not_permitted` on the
  next call.
- **Another app's sandbox:** its owner name names a different `(project, app)` or share, so it gets
  401.
- **POST, PUT, DELETE, or an undeclared host:** no rule matches, so the gateway denies it.
- **Symlinked entry file:** refused before the run, as for every workspace app today.

### Build list (one PR)

1. **Manifest field.** `MiniWebAppManifest.Parse` reads `egressKeys` (at most 4, each `host` +
   `port`). `MiniWebAppInfo` gets `EgressHosts` as `Id(14)` (`Category` stays `Id(12)`). An app that declares it is OwnerOnly in
   the workspace. *Done:* manifest unit tests cover valid, too many, bad host, and a port out of
   range.
2. **Per-user key read.** Add a read of one user's key scopes next to
   `IWorkspaceConnectionsReader.ReadAsync`, which today reads only the workspace owner's.
   *Done:* a unit test returns a recipient's keys, not the publisher's.
3. **Rules.** `WorkspaceEgress.BuildKeyedApp` takes the declared hosts and builds the rules for both keyed modes. It adds app deny rules first, then
   one GET/HEAD allow rule and one webhook provider per host:port (`app-egress-<n>`). It is used by
   both sandbox kinds. *Done:* a unit test compares the rule list for one host.
4. **Private sandbox per app.** A separate `KeyedMiniWebAppSessionGrain`, keyed by `(workspace,
   app)`, with its own `KeyedMiniWebAppSessionsJson` map on the workspace row (no backfill of the
   Email Pulse private session). It mounts the workspace's `DirectoryRelPath`, after the same
   `ValidId` / `HasRegularFile` checks as other apps. *Done:* two keyed apps in one workspace get
   separate sessions, and each is refused the other's rule.
5. **Share policy.** `MiniWebAppSharePolicy` gains `EgressKeys = 2`. The share version records the
   declared hosts. The share page and the recipient's install consent list them ("uses your own key
   for …"). Remove the `OwnerOnly` refusal for keyed apps (`MiniWebAppCodeShareGrains.cs`).
   *Done:* a recipient installs the app and sees the host list.
6. **Token check.** Add one app-key branch to `EgressTokenAuthority`. It resolves the viewer (the
   private owner, or the share recipient), checks the live session, webhook key and policy hash, and
   finds that viewer's single key for host:port. It then applies `KeyRefusal` and
   `DeniesAppRequest`, and answers `perRequest: true` with the key id in the verdict. The web tier
   (`EgressTokenEndpoints.cs`) injects headers for `app-egress-<n>` from that verdict key id, the
   same way it handles `key-<id>` today. *Done:* one integration test per refusal above, including
   delete-then-request and two matching keys. Plus one webhook-endpoint test that returns the key's
   headers.
7. **Agent path and prompt.** `CaptureAsync` passes the conversation owner, so debug runs use the
   private sandbox. The Builder prompt (`MiniWebAppBuilderMode.cs`) documents `egressKeys`, explains
   that share packages must be self-contained, and says never to fake data around a 403.
   *Done:* the agent's `TestMiniAppRequest` returns live rows.
8. **Republish and hand test.** Republish the AWB LocalHost and the AgentOS web tier. Test the Sumit
   report as owner and from a second account. *Done:* screenshots of both views on
   agentos.botnics.com.

### Existing code this reuses

- Sign-in and owner-only launch: `MiniWebAppEndpoints.cs`; hiding from others:
  `MiniAppsRpcHandlers.cs`.
- Private sandbox: `PrivateMiniWebAppSessionGrain.cs`, `EfWorkspaceSandboxStore.cs`.
- Share sandbox, package-only, recipient state: `MiniWebAppCodeShareGrains.cs`.
- Token branches for private and share: `EgressTokenAuthority.cs`.
- Today's block on the shared apps sandbox, which stays: `SandboxOwner.cs`,
  `EgressTokenAuthority.cs`.

