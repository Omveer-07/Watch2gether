# Running a private relay

Direct rooms work without this service. A relay is useful when the host
can't accept inbound connections and both PCs can reach an HTTPS server
you control. See [client setup](../INTERNET.md#using-a-private-relay).

Run one server process per hostname. Room membership, playback state and
the host's media connection live in that process. A restart ends every room.
The relay needs no database or movie directory.

## Docker Compose

Use the source checkout for this option. You need Docker Engine, Compose
v2.17 or newer and a DNS name pointing to the Linux host. Publish an AAAA
record only if IPv6 works. Allow TCP 80 and 443 for Caddy. Keep 5178 private.

From the repository root, prepare the environment file once.

```sh
cd deployment
umask 077
test -e .env || cp .env.example .env
openssl rand -hex 32
```

Edit `.env` in a private terminal. Put the random value in
`WATCH2GETHER_HOST_KEY` and set `W2G_DOMAIN` to the hostname alone,
for example `relay.example.org`. Keep the key out of Git and guest
installations. Anyone with the key can host rooms on this server.

```sh
chmod 600 .env
docker compose config --quiet
docker compose build --build-arg VERSION=0.5.0 relay
docker compose up -d
docker compose ps
curl --fail https://relay.example.org/
```

Replace the example hostname with yours. Expect `Watch2Gether server is running.`
That response checks routing and TLS. Test a room and a seek separately
to check WebSockets and media ranges.

Caddy shares the relay container's network namespace. It handles TLS and
forwards HTTPS and WebSocket traffic to `127.0.0.1:5178`. The supplied
configuration trusts the local proxy. Keep other services out of that
namespace. The Compose file fixes the internal port at 5178.

To stop the services, run `docker compose down`. Keep the certificate
volumes and private `.env` when upgrading. Rebuild from the desired revision
and recreate the services. Changing the host key requires restarting the
relay and distributing the replacement privately to hosts.

## Native Linux service

Use the Linux x64 server archive with the ASP.NET Core 10 runtime and Caddy.
The Windows client stays on the participants' PCs.

1. Extract the archive to `/opt/watch2gether`. Copy the included
   `deployment/watch2gether.service` to `/etc/systemd/system/`.
2. Copy `deployment/.env.example` to `/etc/watch2gether/relay.env`. Make
   the file root-owned with mode 600. Set the host key as above. Leave
   `WATCH2GETHER_CLOUD` and `WATCH2GETHER_PROXY` enabled.
3. Install `deployment/Caddyfile` as `/etc/caddy/Caddyfile`. Replace
   `{$W2G_DOMAIN}` with your hostname. Caddy runs separately and doesn't
   inherit the relay service's environment file. Keep the proxy port and
   `WATCH2GETHER_PORT` in sync.

```sh
sudo systemctl daemon-reload
sudo systemctl enable --now watch2gether
sudo caddy validate --config /etc/caddy/Caddyfile
sudo systemctl restart caddy
```

## Limits and privacy

The sample settings allow 10 rooms with a four-hour lifetime and a shared
40 Mbps outgoing media budget. Adjust `WATCH2GETHER_MAX_ROOMS`,
`WATCH2GETHER_ROOM_MINUTES` and `WATCH2GETHER_MBPS` for your connection.
A throughput limit doesn't cap your monthly transfer bill.

The host sends requested blocks over an authenticated WebSocket at `/relay`.
The server keeps up to eight recent blocks per connected movie in memory
(up to 2 MiB) and can answer identical reads from that cache. Every guest
still needs an individual media grant. The operator can inspect the stream.
Keep request credentials, query strings and media URLs out of logs.
