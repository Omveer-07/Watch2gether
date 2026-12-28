# Linux relay deployment

Run one instance per service hostname. All rooms and host sockets live in that
process. A restart closes rooms. No movie volume, database, host network or
public Kestrel port is needed. This is a private pilot configuration.

## Docker Compose on a Linux VPS

1. Use an updated Linux host with Docker Engine and Compose v2.17+.
   Point a DNS A record at its public IP. Publish AAAA only if IPv6 works.
   Permit inbound TCP 80 and 443 for Caddy and restrict management access.
   Keep 5178 closed. Do not forward any port on participants' routers.
2. Copy the project to the server. From its root, prepare the configuration
   once. Do not replace an existing secret during upgrades.

```sh
cd deployment
umask 077
test ! -e .env && cp .env.example .env
# Generate the value for WATCH2GETHER_HOST_KEY in a private terminal.
openssl rand -hex 32
# Set the key and W2G_DOMAIN (DNS name only) in the private file.
nano .env
chmod 600 .env
docker compose config --quiet
docker compose up -d --build
docker compose ps
curl --fail https://YOUR_DOMAIN/
```

3. Expect the Watch2Gether server greeting. Verify a valid certificate and
   run the Internet tests in INTERNET.md. Set the public client origin to
   `https://YOUR_DOMAIN`. Keep the host key only on the VPS and approved
   host machines. Never put it in a URL, image, guest package or Git.
4. Use `docker compose down` to stop. Keep the certificate volumes.
   Rebuild and recreate both services for upgrades. Roll back by rebuilding
   the previous tested revision with the same private environment.

Caddy and the app share one Compose network namespace. Only Caddy accepts
external connections. It manages TLS certificates, redirects HTTP, and
proxies HTTPS and WSS to the loopback listener. Kestrel accepts a single
trusted forwarding hop and requires an HTTPS scheme. Do not put an untrusted
service in the same namespace. The Caddy admin API and access logging are
off. Avoid logging authorization headers, SignalR query strings and media
URLs. Docker administrators can read container environment variables.

## Native Linux alternative

Install the ASP.NET Core 10 runtime and Caddy. Extract the framework-dependent
Linux archive into /opt/watch2gether. Install watch2gether.service in
/etc/systemd/system and put the filled .env.example at
/etc/watch2gether/relay.env, owned by root with mode 600. Keep the proxy
and cloud flags true. Use the supplied Caddyfile with the actual hostname
in place of `{$W2G_DOMAIN}`. Keep the loopback port in sync.

```sh
sudo systemctl daemon-reload
sudo systemctl enable --now watch2gether
sudo caddy validate --config /etc/caddy/Caddyfile
sudo systemctl restart caddy
```

Use a dedicated VPS without untrusted local accounts. Run either native or
Compose deployment. Rotate the key by replacing it and restarting the relay.
Schedule OS and runtime patches, resource alerts and provider egress alerts.
A throughput cap alone cannot guarantee a monthly bill. Budget for every guest.
Only participants authorized to share and receive the media should use it.
