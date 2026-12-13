# Installing on Windows

On Windows the desktop app is installed with the MSI, and the headless service from its portable archive as a
Windows service. Run the commands in this chapter in **PowerShell**; the ones that change the system need
*Run as Administrator*.

## Install the desktop app (MSI)

1. Copy `ProtoServer-<version>-x64.msi` to the computer and double-click it, or install it silently:

   ```powershell
   msiexec /i ProtoServer-1.0.0-x64.msi /qn /l*v protoserver-install.log
   ```

2. Start **ProtoServer** from the Start menu.

The MSI installs per machine into `C:\Program Files\ProtoServer`, adds a Start menu shortcut, and upgrades an older
version in place. Your project and settings live in `%AppData%\ProtoServer` and are never touched by an upgrade or an
uninstall.

The first time the runtime starts, **Windows Defender Firewall** may ask whether ProtoServer may accept connections.
Allow it on the networks where OPC UA clients connect, or open the port yourself (as Administrator):

```powershell
New-NetFirewallRule -DisplayName "ProtoServer OPC UA" -Direction Inbound -Protocol TCP -LocalPort 4840 -Action Allow -Profile Domain,Private
```

### Portable desktop app

Without the MSI, extract `ProtoServer-<version>-win-x64.zip` anywhere (a USB stick works too) and run
`ProtoServer.exe`. To keep the project beside the program, start it with a data folder of its own:

```powershell
$env:PROTOSERVER_DATA_DIR = "$PWD\data"; .\ProtoServer.exe
```

## Install the headless service

The repository contains `deploy/install-windows-service.ps1`, which registers the service, points it at a data
folder of its own (`C:\ProgramData\ProtoServer`), sets it to restart after a failure, and prints the first API key.

1. Extract the service package into its program folder (as Administrator):

   ```powershell
   $dest = 'C:\Program Files\ProtoServer Service'
   New-Item -ItemType Directory -Force $dest | Out-Null
   Expand-Archive .\ProtoServer.Service-1.0.0-win-x64.zip -DestinationPath $dest -Force
   ```

2. Register and start the service:

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\deploy\install-windows-service.ps1 -Path 'C:\Program Files\ProtoServer Service' -DataDir 'C:\ProgramData\ProtoServer'
   ```

3. **Save the API key** the script prints, on the line `(first run: created admin key 'default': <key>)`. Only a hash is
   stored, so the key cannot be shown again; a lost key is replaced with `keys create` (see
   [API keys](service-configuration.md#api-keys)).

4. Check it:

   ```powershell
   Get-Service ProtoServer
   Invoke-RestMethod http://127.0.0.1:5080/health
   ```

The service is named **ProtoServer** (display name *ProtoServer OPC UA gateway*), starts automatically at boot and runs
as `LocalSystem`. Manage it like any other service:

```powershell
Restart-Service ProtoServer
Stop-Service ProtoServer
Start-Service ProtoServer
```

If the service stops right after starting, look in **Event Viewer ▸ Windows Logs ▸ Application**, or run the program
in a console with the service's data folder to see the error directly (stop the service first):

```powershell
$env:PROTOSERVER_DATA_DIR = 'C:\ProgramData\ProtoServer'
& 'C:\Program Files\ProtoServer Service\protoserver-service.exe'
```

> [!TIP]
> To run the service under a dedicated account instead of `LocalSystem`, create the account, give it modify rights on
> `C:\ProgramData\ProtoServer`, and set it with
> `sc.exe config ProtoServer obj= ".\protosvc" password= "<password>"`.

### Run commands against the service's data

Command-line tools (`keys`, `audit`, `export`, `harden`, …) work on the data folder named by `PROTOSERVER_DATA_DIR`.
Point your shell at the service's folder first, or you will be looking at your own `%AppData%\ProtoServer`:

```powershell
$env:PROTOSERVER_DATA_DIR = 'C:\ProgramData\ProtoServer'
& 'C:\Program Files\ProtoServer Service\protoserver-service.exe' keys list
```

### Open the firewall

OPC UA clients on other computers need port 4840. The REST API listens on loopback only until you configure HTTPS
(see [Exposing the API on the network](service-configuration.md#exposing-the-api-on-the-network)); open its port
only then:

```powershell
New-NetFirewallRule -DisplayName "ProtoServer OPC UA" -Direction Inbound -Protocol TCP -LocalPort 4840 -Action Allow
New-NetFirewallRule -DisplayName "ProtoServer API (HTTPS)" -Direction Inbound -Protocol TCP -LocalPort 5080 -Action Allow
```

## OPC DA on Windows

The OPC DA driver reads classic OPC servers through the *OPC Core Components* (install the redistributable from the
OPC Foundation). Their Automation wrapper is 32-bit, so build the desktop app or service for `win-x86` when you need
OPC DA:

```powershell
dotnet publish ProtoServer.Service -c Release -r win-x86 --self-contained true -o artifacts\portable\ProtoServer.Service-win-x86
```

## Remove

```powershell
# Desktop app: Settings > Apps > ProtoServer > Uninstall, or
msiexec /x ProtoServer-1.0.0-x64.msi /qn

# Service (as Administrator); the data folder is kept
.\deploy\install-windows-service.ps1 -Uninstall
Remove-Item 'C:\Program Files\ProtoServer Service' -Recurse -Force
```
