# Installing on macOS

On macOS the headless service runs as a **launchd** daemon and the desktop app from the user's Applications area.
Use `osx-arm64` packages on Apple silicon (M1 and newer) and `osx-x64` on Intel Macs. Check which you have with
`uname -m` (`arm64` or `x86_64`).

## Before you start: unsigned programs

The ProtoServer packages are not notarized by Apple. Two commands make them acceptable to macOS; run them on every
folder you unpack (shown in the steps below):

```bash
xattr -dr com.apple.quarantine <folder>                  # files downloaded with a browser are quarantined by Gatekeeper
codesign --force --sign - <folder>/<program>      # Apple silicon only runs signed code: sign it ad hoc
```

Packages built on the same Mac are not quarantined and are already signed ad hoc, so both commands are harmless
there.

## Install the headless service (launchd)

### 1. Unpack the program and create the data folder

```bash
sudo mkdir -p /usr/local/protoserver /usr/local/var/protoserver /usr/local/var/log
sudo tar -xzf ProtoServer.Service-1.0.0-osx-arm64.tar.gz -C /usr/local/protoserver
sudo xattr -dr com.apple.quarantine /usr/local/protoserver
sudo codesign --force --sign - /usr/local/protoserver/protoserver-service
sudo chown -R "$(whoami)" /usr/local/var/protoserver
```

The daemon runs under your account in this chapter (it needs no administrator rights to run). To use a dedicated
account instead, create a standard user in **System Settings ▸ Users & Groups**, give it the data folder with
`sudo chown -R <user> /usr/local/var/protoserver`, and put its short name in the plist in step 3.

### 2. Create the first API key

```bash
PROTOSERVER_DATA_DIR=/usr/local/var/protoserver /usr/local/protoserver/protoserver-service keys list
```

The first line, `(first run: created admin key 'default': <key>)`, shows the admin key. **Save it now**: only its
hash is stored.

### 3. Install the launchd daemon

The daemon definition is `deploy/com.rizzdaddysolutions.protoserver.plist` in the repository:

```bash
sudo curl -fsSL -o /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist \
  https://raw.githubusercontent.com/RizzDaddySolutions/RizzServer/main/deploy/com.rizzdaddysolutions.protoserver.plist
sudo sed -i '' "s/PROTOSERVER_USER/$(whoami)/" /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
sudo chown root:wheel /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
sudo chmod 644 /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
sudo launchctl bootstrap system /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
```

It starts `protoserver-service` at boot with `PROTOSERVER_DATA_DIR=/usr/local/var/protoserver`, restarts it after a
crash, and writes its output to `/usr/local/var/log/protoserver.log`.

### 4. Check it

```bash
sudo launchctl print system/com.rizzdaddysolutions.protoserver | grep -E 'state|pid'
curl http://127.0.0.1:5080/health
tail -f /usr/local/var/log/protoserver.log
```

### Everyday commands

```bash
sudo launchctl kickstart -k system/com.rizzdaddysolutions.protoserver     # restart
sudo launchctl bootout system/com.rizzdaddysolutions.protoserver          # stop and unload
sudo launchctl bootstrap system /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist   # load and start
```

Service settings are in `/usr/local/var/protoserver/service.json` (see
[Configuring the headless service](service-configuration.md)). For environment variables, add them to the
`EnvironmentVariables` dictionary of the plist, then `bootout` and `bootstrap` again.

### Firewall

If the macOS firewall is on (**System Settings ▸ Network ▸ Firewall**), allow incoming connections for the program:

```bash
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --add /usr/local/protoserver/protoserver-service
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --unblockapp /usr/local/protoserver/protoserver-service
```

## Install the desktop app

```bash
mkdir -p ~/Applications/ProtoServer
tar -xzf ProtoServer-1.0.0-osx-arm64.tar.gz -C ~/Applications/ProtoServer
xattr -dr com.apple.quarantine ~/Applications/ProtoServer
codesign --force --sign - ~/Applications/ProtoServer/ProtoServer
~/Applications/ProtoServer/ProtoServer
```

The package is a plain program folder rather than an `.app` bundle, so it starts from Terminal (or from a Finder
double-click on `ProtoServer`, which opens a Terminal window beside it). The app keeps its project and settings in
`~/Library/Application Support/ProtoServer`.

Serial adapters appear as `/dev/tty.usbserial-…` or `/dev/tty.usbmodem…`; list them with `ls /dev/tty.*`. Most
USB-serial adapters need the vendor's driver (FTDI, Prolific, Silicon Labs CP210x, WCH CH34x).

> [!NOTE]
> The desktop app stores API keys in your login **Keychain**. The first time it reads a saved key, and again after you
> replace the program with a new build, macOS asks whether ProtoServer may use the item: choose **Always Allow**.

## Remove

```bash
sudo launchctl bootout system/com.rizzdaddysolutions.protoserver
sudo rm /Library/LaunchDaemons/com.rizzdaddysolutions.protoserver.plist
sudo rm -rf /usr/local/protoserver /usr/local/var/log/protoserver.log
sudo rm -rf /usr/local/var/protoserver          # only if you no longer need the project, keys and certificates
rm -rf ~/Applications/ProtoServer
```
