# Outposts: run sandboxes inside your own network

An **outpost** is a sandbox gateway that runs on your machine or in your network, behind your firewall.
AWB never connects in. A small program, the **connector**, dials out to AWB and carries AWB's requests to your gateway.

- A project bound to an outpost runs all its sandboxes there. Its files stay on your disk.
- The gateway publishes on `127.0.0.1` only. Nothing listens on your network.
- Turn it on in AWB with `Outposts:Enabled=true` (see `CLAUDE.md`, "Off-by-default feature flags").

```mermaid
flowchart LR
  AWB["AWB (silo + web)"] -- "wss /outpost/{id}<br/>(connector dials out)" --- C[connector]
  C -- "http 127.0.0.1:3200" --> G[gateway]
  G --> S[sandboxes]
  S -- "only way out" --> P[egress proxy]
  G -- "webhooks, egress tokens" --> U["connector up relay :7801"]
  U -- "over the same socket" --> AWB
```

## Choose a setup

| Setup | Gateway | Connector | Status |
| --- | --- | --- | --- |
| **Linux + Docker** (the kit) | Docker, from `deploy/outpost/` | Docker, same compose file | Supported, tested (below) |
| Gateway you already run | yours | executable or systemd unit | Supported |
| Windows or macOS, native gateway | native (`SANDBOX_BACKEND=local`) | executable | Not yet: no native gateway release |
| Windows with WSL | Docker inside WSL (the kit) | inside WSL | Should work as Linux; not tested |

What "tested" means for the kit:

- **CI, every push** (`scripts/ci/outpost-kit-smoke.sh`, ubuntu-latest): `init.sh` and this compose file with the pinned
  gateway, proxy and sandbox images, this commit's connector, and a stand-in for AWB. It checks that the connector
  attaches with the token file; that a sandbox reaches an allowed HTTPS host through the proxy, gets the proxy's 403 for
  any other, and has no way out without it; that a sandbox reaches neither the up relay nor the gateway, directly or
  through the proxy; and the connector's restarts (network drop, crash, exit 3 and 4 holding, recreate, a new token).
- **By hand only** (a Linux host with a real AWB over an SSH tunnel, 2026-11-28): the Outposts dialog showing it online,
  a command run from a chat, a clean stop and reattach, and a new token from the dialog. CI never runs a real AWB, so
  webhooks and egress keys through the up relay are tested only by the server's tests and that run.

## Install with the kit (Linux + Docker)

You need Docker Engine with Compose v2, `openssl`, and pull access to the connector image (see "Image access").

1. **Register the outpost.** In AWB, open header ⋯ › Outposts and fill in "Register an outpost". It is your own outpost
   unless you tick **For the whole organization** (tenant admins only; the box shows only when you may register both
   kinds).
2. **Save the token now.** AWB shows it once. It also shows two lines for `.env` (`AWB_SERVER`, `OUTPOST_ID`).
3. **Copy the kit.** Copy the `deploy/outpost/` folder to the host, for example to `~/outpost/`.
4. **Run `./init.sh`.** It makes the folders, the gateway app id and key (`secrets/gateway-app-key`,
   `secrets/app-secrets.json`), the egress proxy's CA, and the random values in `.env`. It never prints a secret.
   Run it again any time: it keeps what exists.
5. **Fill in `.env`.** Paste the two lines from step 2.
6. **Write the token file.** Put the token in `secrets/outpost.token` and run `chmod 600 secrets/outpost.token`.
   Do not paste it into a shell command: it would land in your shell history.
7. **Start it.** `docker compose pull && docker compose up -d`.
8. **Check "connected".** The Outposts dialog shows the outpost online. Project settings shows "Outpost {name}: online".
   Then bind a project to the outpost (New project or Project settings › Outpost) and run a command in a chat.

Logs: `logs/connector/connector.jsonl`, `logs/gateway/`, `logs/egress-proxy/`. Backups: `backups/` (a restic
repository, encrypted with `BACKUP_REPO_KEY` from `.env`; keep a copy of that key somewhere else).

## Run the connector beside your own gateway

Use the self-contained executable from CI (artifact `outpost-connector` of a manual run, kept 7 days: `win-x64`,
`linux-x64`, `osx-arm64`; start one with `gh workflow run ci.yml --ref main`, leaving `test_filter` empty; push runs
build it but do not upload it), or the image. The Outposts dialog prints the command line. The
important options:

- `--server`: AWB's address. Use `wss://` in production. Plain `ws://` works only on loopback.
- `--gateway http://127.0.0.1:3200`, `--app-id`, `--app-key-file`: your gateway and its app's key.
- `--up-listen <ip:port> --up-base-url <url>`: the up relay (see below). Give both or neither. Without it, sandboxes get
  no webhooks and no egress keys.

On Linux, `deploy/outpost/awb-outpost-connector.service` is a sample systemd unit.

## Stops, restarts and exit codes

- **SIGTERM or Ctrl+C:** a dialing connector sends a close frame ("connector stopping") and exits 0. A held kit connector (below) has no socket: it sends no close frame and exits with the code it held after, 3 or 4.
- **AWB keeps the outpost for the reconnect grace** (`Outposts:ReconnectGraceSeconds`, default 30 s) even after a clean
  stop. A restart or an upgrade is still not seamless for every request:
  - The new process is a new connector. Requests it has not seen yet are sent to it, but of those the old one already
    received, only GET and HEAD are sent again. The rest (writes) fail `outcome_unknown`: they may or may not have run.
  - Only MCP tool calls wait for the connector. Sandbox owner calls (start, bind, env) fail at once with
    `outpost_offline` until it is back.
  - If no connector comes back within the grace, pending requests fail and each open chat gets an
    "Outpost {name} disconnected" notice.
- **Exit 2:** bad arguments, an up-listen address that is not allowed, a log file it cannot open, or an up-listen
  address it cannot bind (in use, or not on this host). Fix the cause it logs, then start it again.
- **Exit 3:** another connector took over this outpost. Stop one of them.
- **Exit 4:** the token was refused or the outpost was revoked. Retrying cannot help.
- systemd: `RestartPreventExitStatus=2 3 4`, so none of these restarts by itself until the next boot. An enabled unit
  starts again after a reboot and dials again: it does not hold across a reboot.
- The kit (Docker): Docker restarts the connector after a crash or a reboot. Where it would exit 3 or 4, the kit's
  connector does not exit: it logs `held`, stays running and never dials again. It also writes a hold file, so it stays
  held across `docker compose restart` or a reboot. If it cannot write that file it logs `hold-failed` and holds in
  memory only: a restart may dial again (a hold file the failed write left behind, even an empty one, still holds). To start it again (after you stopped the other connector, or wrote a new
  token), recreate it: `docker compose up -d --force-recreate connector`.
- **A systemd unit and the kit on one outpost:** the one that dials last takes it. The other stops: the unit exits 3, and
  the kit's connector holds (`held`, still running). Before you
  recreate the kit's connector, stop and disable the unit, or it dials again after the next reboot:
  `sudo systemctl disable --now awb-outpost-connector`.

## Lost or leaked token

AWB stores only a hash of the token, so it cannot show it again.

- **Lost it, or it may have leaked:** header ⋯ › Outposts › **New token** on the outpost's row. AWB shows a new token
  once. The old one stops working at once and the running connector is closed (exit 4). If AWB could not reach the
  connector at that moment, it is closed at its next lease renew, within 15 seconds. Put the new token in
  `secrets/outpost.token`, then start the connector again: with the kit, `docker compose up -d --force-recreate connector`
  (it holds after the 4, so it does not attach by itself); with systemd, `sudo systemctl restart awb-outpost-connector`.
  Projects stay bound. The connector that comes back is a new one, so the restart rules above apply.
- **Done with the outpost:** **Revoke** it. A revoke closes the connector for good and frees bound projects to move to
  another gateway; their files stay on the outpost.

The owner makes a new token for their own outpost; a tenant admin for an organization outpost.

## Who may add an outpost

- Anyone may register their own outpost, while their tenant groups allow it. Tenant settings › a group › "May add their
  own outposts" (on for Everyone by default). Off for all of a member's groups: they cannot register one or bind a
  project to one, and a project already on one refuses to start (`outpost_not_permitted`) until it is moved.
- Only tenant admins register organization outposts. The group setting does not affect them.

## Image access

The gateway, egress proxy and sandbox images (`ghcr.io/achieveai`, pinned in `compose.yaml`) are public: they pull
without a login, as in the CI smoke. The connector image `ghcr.io/achieveai/awb-outpost-connector` is pushed from `main`
by CI and is not public yet: ask us for a pull token (a GitHub token with `read:packages`) and run `docker login ghcr.io`
once on the host, or build it yourself and set `CONNECTOR_IMAGE` in `.env`.

The gateway cannot pull images itself, so the kit pulls the sandbox image as a compose service (`sandbox-image`) and
the gateway uses `SANDBOX_IMAGE_PULL=never`.

## Why the up relay must stay private

The up relay is the door from your gateway into AWB. AWB checks a per-outpost secret on every webhook and egress call
behind it, and that secret is the only guard. So no sandbox may reach it.

- The connector refuses to listen anywhere but loopback, `docker0` or a `br-*` bridge address (exit 2).
- In the kit, the connector uses the host's network and listens on `br-awb-outpost` (172.31.121.1). Sandboxes sit on
  `awb-outpost-internal`, which has no route to that bridge. Their only way out is the egress proxy.
- The gateway is not on `awb-outpost-internal` either, so a sandbox cannot call the gateway's API. It drives sandboxes
  through the Docker socket.
- **Never add a gateway egress rule that lets sandboxes reach the relay's address or port.**
- A native gateway (`SANDBOX_BACKEND=local`) runs sandbox processes on the host itself, where loopback is reachable.
  There, the relay is guarded only by its secret. Use Docker sandboxes when that matters.

## What an outpost project gets

- The owner's connections (GitHub, Azure DevOps, Microsoft 365) and the owner's own egress keys.
- On an **organization** outpost, also the tenant's shared keys the owner's groups grant. The outpost's egress proxy
  sees those header values, so only an outpost the organization's admins run gets them. A user's own outpost never does.
- Never the deployment's operator providers, workspace plugin MCP, marketplaces, Mini Apps or browser debug
  (`not_on_outpost`).
