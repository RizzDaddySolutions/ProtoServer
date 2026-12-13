# Upgrades, backups and removal

## What to back up

Everything that makes up an installation is in its data folder. Back up the whole folder; these files matter most:

| File | Contents | Without it |
|---|---|---|
| `config.json` | The project: channels, devices, tags, templates, outputs, OPC UA settings and users | Configuration is lost |
| `secret.key` | Key that encrypts the passwords in `config.json` | Driver and output passwords must be entered again |
| `service.json` | API addresses, key hashes, certificate settings (service only) | Keys must be created again |
| `pki/` | OPC UA application certificate and trusted client certificates | Clients must trust the server again |
| `pki-client/` | Certificate of the OPC UA client and the trusted server certificates of OPC UA client channels | Remote OPC UA servers must trust ProtoServer's client again, and their certificates must be trusted again |
| `service-cert.pfx` | Self-signed HTTPS certificate (service only) | Engineering computers must trust a new one |
| `audit.log` | Tamper-evident audit trail | History of changes |
| `plugins/` | Driver plugins installed in the data folder | Plugins must be installed again |

### Back up

```bash
# Linux
sudo tar -czf protoserver-backup-$(date +%F).tar.gz -C /var/lib protoserver

# macOS
sudo tar -czf protoserver-backup-$(date +%F).tar.gz -C /usr/local/var protoserver

# Docker
docker run --rm -v protoserver-data:/data -v "$PWD":/backup alpine tar -czf /backup/protoserver-backup.tar.gz -C /data .
```

```powershell
# Windows service
Compress-Archive C:\ProgramData\ProtoServer "protoserver-backup-$(Get-Date -Format yyyy-MM-dd).zip"
# Desktop app
Compress-Archive "$env:APPDATA\ProtoServer" "protoserver-desktop-backup.zip"
```

The files can be copied while the service runs. For a project kept as code, `protoserver-service export project.yaml`
writes a reviewable file without secrets.

### Restore

Stop the service, put the files back into the data folder (owned by the service account on Linux:
`sudo chown -R protoserver:protoserver /var/lib/protoserver`), and start it again.

## Upgrade

Upgrades keep the data folder; only the program is replaced. Build the new packages first (see
[Building the packages](building-packages.md)), back up, then:

**Windows desktop app**: run the new MSI. It replaces the older version in place.

**Windows service** (PowerShell as Administrator):

```powershell
Stop-Service ProtoServer
Expand-Archive .\ProtoServer.Service-1.1.0-win-x64.zip -DestinationPath 'C:\Program Files\ProtoServer Service' -Force
Start-Service ProtoServer
```

**Linux service**:

```bash
sudo systemctl stop protoserver
sudo rm -rf /opt/protoserver.old && sudo mv /opt/protoserver /opt/protoserver.old
sudo mkdir /opt/protoserver
sudo tar -xzf ProtoServer.Service-1.1.0-linux-x64.tar.gz -C /opt/protoserver
sudo chown -R root:root /opt/protoserver
sudo systemctl start protoserver
```

To roll back, stop the service, swap `/opt/protoserver.old` back, and start it.

**macOS service**:

```bash
sudo launchctl bootout system/com.rizzdaddysolutions.protoserver
sudo rm -rf /usr/local/protoserver && sudo mkdir /usr/local/protoserver
sudo tar -xzf ProtoServer.Service-1.1.0-osx-arm64.tar.gz -C /usr/local/protoserver
sudo xattr -dr com.apple.quarantine /usr/local/protoserver
sudo codesign --force --sign - /usr/local/protoserver/protoserver-service
sudo launchctl bootstrap system /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
```

**Docker**: rebuild the image and recreate the container (see [Installing with Docker](docker.md#update)).

**Portable desktop app** (all platforms): replace the program folder.

After an upgrade, run the checks in [Verifying the installation](verifying.md). Projects saved by older versions are
migrated automatically when they are loaded.

> [!NOTE]
> On macOS, the Keychain asks once more whether the new build of the desktop app may read the saved API keys. Choose
> **Always Allow**.

## Upgrading from RizzServer

ProtoServer was called RizzServer before. An existing installation keeps working after the upgrade:

- **Data folder.** The desktop app (and a service without a data-folder variable) copies the old per-user folder
  (`%APPDATA%\RizzServer`, `~/.config/RizzServer`) to `ProtoServer` the first time it starts, if the new folder doesn't exist yet.
  The old folder is left in place; delete it once you're happy with the upgrade.
- **Environment variables.** Every `PROTOSERVER_*` variable falls back to the old `RIZZSERVER_*` name
  (`RIZZSERVER_DATA_DIR`, `RIZZSERVER_API_KEY`, `RIZZSERVER_API_URLS`, `RIZZSERVER_SECRET_KEY`, ...), so existing unit files,
  scripts and containers find their data. Rename them when convenient.
- **Saved API keys.** The desktop app reads a key saved by RizzServer and moves it to the new name in Windows Credential Manager,
  the macOS Keychain or the Linux keyring.
- **Windows installer.** The MSI keeps the same upgrade code, so it replaces RizzServer (now in `C:\Program Files\ProtoServer`).
- **Docker.** The compose volume is now `protoserver-data`. To keep using the old one, declare it in `deploy/docker-compose.yml`
  as `protoserver-data: { external: true, name: deploy_rizzserver-data }` (the name `docker volume ls` shows).
- **What changes for you.** The service executable is now `protoserver-service`, so a service registered under the old name
  (systemd `rizzserver`, Windows service `RizzServer`, launchd `com.rizzdaddysolutions.rizzserver`) has to be re-registered with
  the new files in `deploy/`; point it at the old data folder (or move the folder) to keep the project, keys and certificates.
  The OPC UA endpoint is now `opc.tcp://<host>:4840/ProtoServer` and the root folder `Objects/ProtoServer`; NodeIds
  (`ns=2;s=Channel.Device.Tag`) are unchanged. Because the application URI is now `urn:<host>:ProtoServer`, the server creates
  a new OPC UA application certificate on first start, and OPC UA clients have to trust it once.

## Removal

Each installation chapter ends with the commands that remove it: [Windows](windows.md#remove), [Linux](linux.md#remove),
[macOS](macos.md#remove). Removing the program never deletes the data folder; delete it yourself only when the
project, keys and certificates are no longer needed.

To remove the API keys saved by the desktop app, use **Forget saved key** in **Connect to Service** for each address,
or the commands in [Where the key is stored](connecting-the-desktop-app.md#where-the-key-is-stored).
