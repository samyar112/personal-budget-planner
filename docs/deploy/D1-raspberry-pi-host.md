# D1 — Raspberry Pi OS and Docker host

Runbook and evidence for issue #23. Each step lists what was done, why, and
the output that verified it. No secrets, IPs, Wi-Fi names or keys belong here:
this repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | Pi OS Lite 64-bit flashed with hostname, user, locale, timezone | Done |
| 2 | SSH public-key only; password login disabled | Done |
| 3 | Full update; `unattended-upgrades` enabled | Done |
| 4 | `ufw` allows SSH only | Done |
| 5 | Docker Engine + Compose plugin from Docker's apt repo | Done |
| 6 | Tailscale installed, Pi joined to tailnet | Done |
| 7 | SSH from the Mac over Tailscale | Done |

## Hardware

- Raspberry Pi 5, boot from microSD (high-endurance recommended; SD cards wear
  under database writes — a USB SSD is a later upgrade)
- Network: Wi-Fi (no Ethernet available)

## 1. Flash the OS

**Done:** Raspberry Pi Imager v2.0.3 on the Mac, OS customisation applied before
writing.

| Setting | Value | Why |
|---|---|---|
| Device | Raspberry Pi 5 | |
| OS | Raspberry Pi OS Lite (64-bit) | No desktop: smaller attack surface, fewer updates. arm64 needed for .NET and Postgres images |
| Hostname | `vaultpi` | Short, no personal data, works as `vaultpi.local` and as a Tailscale name |
| Username | `devcraft` | Not a default (`pi`, `admin`, `root`) that scanners try first |
| Timezone | Local | Logs and cron times read correctly |
| SSH | Enabled, public-key only | Password guessing becomes impossible |
| Raspberry Pi Connect | Off | Tailscale is the one remote-access path; a second one is more to secure |

**SSH key (on the Mac):**

```bash
ssh-keygen -t ed25519 -C "mac-to-pi" -f ~/.ssh/id_ed25519   # with a passphrase
ssh-add --apple-use-keychain ~/.ssh/id_ed25519              # passphrase kept in Keychain
```

`id_ed25519.pub` (public) was loaded into Imager. `id_ed25519` (private) never
leaves the Mac. Ed25519 is chosen over RSA for shorter keys and modern defaults.

**Verified:**

```text
$ hostnamectl | grep -E 'hostname|Operating|Architecture'
 Static hostname: vaultpi
Operating System: Debian GNU/Linux 13 (trixie)
    Architecture: arm64
```

Reached from the Mac by mDNS (`ping vaultpi.local`), no IP lookup needed.

## 2. Key-only SSH

Set by Imager at flash time; confirmed on the running system:

```text
$ sudo sshd -T | grep -E 'passwordauthentication|pubkeyauthentication'
pubkeyauthentication yes
passwordauthentication no

$ sudo sshd -T | grep -E "^(kbdinteractiveauthentication|permitrootlogin)"
permitrootlogin without-password
kbdinteractiveauthentication no
```

Keyboard-interactive (a second password-style path) is also off, and root can
log in only with a key — and root has no authorized key.

Login with `ssh devcraft@vaultpi.local` succeeded without a password prompt.

## 3. Updates and unattended-upgrades

```bash
sudo apt update && sudo apt full-upgrade -y
sudo apt install -y unattended-upgrades
sudo dpkg-reconfigure -plow unattended-upgrades   # Yes
```

**Why:** in D5 the Pi becomes reachable from the internet; unpatched known
vulnerabilities are the most common way servers are compromised. Default
config installs security updates only, and does **not** auto-reboot, so the app
never restarts unannounced. App containers are not touched by apt.

**Verified:**

```text
$ sudo unattended-upgrade --dry-run --debug 2>&1 | tail -5
fetch.run() result: 0
Packages blacklist due to conffile prompts: []
No packages found that can be upgraded unattended and no pending auto-removals
The list of kept packages can't be calculated in dry-run mode.
upgrade result: True No packages found that can be upgraded unattended and no pending auto-removals
```

(Nothing pending because `full-upgrade` had just run.)

```text
$ systemctl is-enabled unattended-upgrades
enabled
$ cat /etc/apt/apt.conf.d/20auto-upgrades
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
```

## 4. Firewall (ufw)

```bash
sudo apt install -y ufw
sudo ufw default deny incoming
sudo ufw default allow outgoing
sudo ufw allow OpenSSH     # before enable, or the session is cut off
sudo ufw enable
sudo ufw status verbose
```

**Verified:**

```text
$ sudo ufw status verbose
Status: active
Logging: on (low)
Default: deny (incoming), allow (outgoing), disabled (routed)
New profiles: skip

To                         Action      From
--                         ------      ----
22/tcp (OpenSSH)           ALLOW IN    Anywhere
22/tcp (OpenSSH (v6))      ALLOW IN    Anywhere (v6)

$ systemctl is-enabled ufw
enabled
```

A fresh SSH session opened after `enable` succeeded, so the rule order was
correct and access was not lost.

**Risk carried into D2:** Docker writes its own iptables rules and bypasses ufw
for published ports. Container ports must bind to `127.0.0.1` or stay
unpublished.

## 5. Docker Engine and Compose

Installed from Docker's own apt repository, following Docker's Debian guide
(Pi OS 64-bit is Debian 13 trixie on arm64).

```bash
sudo apt-get install -y ca-certificates curl
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/debian/gpg -o /etc/apt/keyrings/docker.asc
sudo chmod a+r /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] \
https://download.docker.com/linux/debian $(. /etc/os-release && echo $VERSION_CODENAME) stable" \
| sudo tee /etc/apt/sources.list.d/docker.list
sudo apt-get update
sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
```

Log cap, `/etc/docker/daemon.json`:

```json
{ "log-driver": "local", "log-opts": { "max-size": "10m", "max-file": "3" } }
```

| Decision | Why |
|---|---|
| Docker's apt repo, not Debian's `docker.io` or the `get.docker.com` script | Current Engine and Compose v2 plugin; signed repo; updates through apt like everything else |
| `local` log driver, 10 MB × 3 per container | Unbounded JSON logs fill and wear the SD card |
| User **not** added to the `docker` group | Membership is equivalent to root without sudo; keeps admin actions behind sudo |

**Verified:**

```text
$ systemctl is-enabled docker containerd
enabled
enabled
$ sudo docker version --format "Engine {{.Server.Version}} ({{.Server.Arch}})"
Engine 29.10.1 (arm64)
$ docker compose version
Docker Compose version v5.8.1
$ sudo docker info --format "Logging driver: {{.LoggingDriver}}"
Logging driver: local
$ sudo docker run --rm hello-world
Hello from Docker!
    (arm64v8)
```

Test image removed afterwards. `ufw` still active.

## 6. Tailscale on the Pi

Installed from Tailscale's own apt repository (Debian trixie), then joined to
the tailnet by browser approval.

```bash
sudo curl -fsSL https://pkgs.tailscale.com/stable/debian/trixie.noarmor.gpg \
  -o /usr/share/keyrings/tailscale-archive-keyring.gpg
sudo curl -fsSL https://pkgs.tailscale.com/stable/debian/trixie.tailscale-keyring.list \
  -o /etc/apt/sources.list.d/tailscale.list
sudo apt-get update && sudo apt-get install -y tailscale
sudo tailscale up --hostname=vaultpi    # prints a login URL; approved in the browser
```

**Why Tailscale:** a WireGuard-encrypted private network between our own
devices. Both ends connect *out* to Tailscale's coordination server, so no
router port is opened and the home IP is never published. In D5, Funnel uses
the same outbound tunnel to expose only the app's web port publicly over
HTTPS. Trade-off: dependency on a third party for remote access and the public
entrance.

**Verified:** (tailnet address omitted)

```text
$ systemctl is-enabled tailscaled
enabled
$ tailscale status
100.x.x.x  vaultpi  <account>  linux  -
```

## 7. SSH from the Mac over Tailscale

Mac app installed with `brew install --cask tailscale-app`, system extension
approved, signed in to the same account; "Start at login" on.

**Why the Mac needs it:** `vaultpi.local` only works on the home Wi-Fi, and the
public app (D5) exposes only the website. The tailnet is the admin path from
anywhere — e.g. restarting a container on defense day from campus.

**Host key check:** the new name `vaultpi` had no saved fingerprint. Before
trusting it, fingerprints over the tailnet were compared with those already
trusted for `vaultpi.local`; all three (Ed25519, ECDSA, RSA) matched.

**Verified:**

```text
$ tailscale status
100.x.x.x  <mac>    <account>  macOS  -
100.x.x.x  vaultpi  <account>  linux  -
$ ssh devcraft@vaultpi
logged in to vaultpi as devcraft
from tailnet 100.x to tailnet 100.x
```

## Follow-ups (not D1 criteria)

- Disable Tailscale key expiry for `vaultpi` in the admin console (default 180
  days would silently drop the server off the tailnet)
- Reserve a DHCP address for the Pi on the router; turn off Wi-Fi power save
- Decide whether to restrict SSH to the tailnet only (`ufw` rule on
  `tailscale0`), closing port 22 on the LAN and the IPv6 gap
- Remove passwordless sudo (decided; before D5 at the latest)

## Problems and fixes

| Problem | Fix |
|---|---|
| SD card was running a broken Kali install | Reflashed with Pi OS Lite; Pi 5 Network Install (Shift at boot) was the fallback if no adapter |
| microSD adapter missing | Found it; flashed from the Mac |
| Imager was ready to write with key-only SSH, but no SSH key existed on the Mac | Caught before writing (would have locked us out); generated Ed25519 key, loaded `.pub` |
| No Ethernet available | Wi-Fi configured in Imager; DHCP reservation and power-save off still to do |

## Open risk

- **Passwordless sudo.** Pi OS gives the first user `NOPASSWD` sudo. Anyone
  holding the SSH key gets root without a second factor. Mitigated by
  key-only SSH with a passphrase-protected key. **Decided:** remove it so
  sudo requires the user's password, at the latest before D5 exposes the Pi.

## Capacity estimate

Untested estimate: roughly 50–100 concurrent active users, low thousands
registered. Bottlenecks before CPU: PDF parsing, bulk Plaid sync writes to the
SD card, home upload bandwidth. To be measured with a load test after D2.

## Decisions an interviewer would push on

- **Single box, no scale-out.** Sized for a portfolio. Path out: managed
  Postgres plus the same API container on any host.
- **Wi-Fi, not Ethernet.** Less stable; mitigate with a DHCP reservation and
  Wi-Fi power-save off.
- **Security-only auto-updates, no auto-reboot.** Low breakage risk, reboots
  stay deliberate.
