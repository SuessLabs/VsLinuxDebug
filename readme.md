# [VS .NET Linux Debugger](https://github.com/SuessLabs/VsLinuxDebug)

<image align="right" width="200" height="200" src="https://github.com/SuessLabs/VsLinuxDebug/blob/master/docs/TuxDebug.png" />

Remotely deploy and debug your .NET C# apps via SSH to Linux using Visual Studio 2022 or 2026.

Get it on the [VS MarketPlace](https://marketplace.visualstudio.com/items?itemName=SuessLabs.VSLinuxDebugger)!

Visual Studio's "attach to process via SSH" is cute, but it lacks deployment and automatic attaching. This project allows you to do just that on your Linux VM or Raspberry Pi over the network!

Suess Labs consulting is sponsored by _Xeno Innovations, Inc._

## Overview

Now developers can build, deploy and debug projects on their remote Linux (Ubuntu, Raspberry PI, etc) devices! Customize your SSH connection to use either a _password_ or a _private key_.

If you enjoy using the extension, please give it a ★★★★★ rating on the [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=SuessLabs.VSLinuxDebugger).

### Supported Remote OS

The following Linux distrobutions have been validated and are supported.

* Ubuntu (20.04 LTS, 22.04 LTS, 24.x LTS)
* Raspberry PI OS

### Usage

![VS Menu](docs/ScreenShot-MenuItems.png)

* Build and upload to remote devices
* Remote debugging*
  * _This is still in the experimental stages. Please use VS' Attach to Process if you have issues_
* VS Linux Debugger will automatically detect and install `vsdbg` for you!

For GUI app debugging, you can use the _Build and Deploy_ feature, however, you must manually _Attach to Process_ via SSH using Visual Studio at this time.

### Getting Started

**Linux**, we'll need **SSH** and **cURL** for access and downloading any missing tools:

```bash
sudo apt install openssh-server
sudo apt install curl
```

**Windows**:

1. Open **Extensions > Linux Debugger > Active Profile > Manage Profiles...** or **Tools > Options > Linux Debugger > General > Manage Profiles...**.
2. Edit **Default** or choose **Add**. Give each profile a unique name and enter the SSH host, port, user and authentication details.
3. Choose **Set Active Profile** and **OK**. The check mark under **Active Profile** identifies the deployment target. You can switch it directly from that menu.
4. Choose **Extensions > Linux Debugger > Build, Deploy and Debug**.

### Profiles

On first use, the extension copies the existing SSH and remote debugger settings into **Default**. Visual Studio 2022 and 2026 share the Windows user’s protected profile file at %LOCALAPPDATA%\SuessLabs\VsLinuxDebugger\profiles.dat. The first instance to initialize the file supplies the original settings. Local Plink and build preferences remain under **General**.

**Active Profile** applies to the current solution. Visual Studio saves the profile ID in your local `.suo` file. Renaming a profile keeps the association. With no solution open, your choice sets the global default. A new solution starts with that default and remembers the target you select or use for deployment.

If the saved profile is missing, deployment pauses and opens **Manage Profiles**. Select a replacement, click **Set as Active Profile**, then **OK** to continue. **Cancel** stops the operation before building or connecting.

**Duplicate** copies a profile, including its credentials. Selecting a row only changes the editor. **Cancel** discards edits. Choose another active profile before removing the current solution’s target. At least one profile must remain.

**Export** lets you choose profiles, key paths, passwords (including key passphrases), and the contents of enabled SSH keys. All are checked by default. Enter a passphrase of at least 12 characters to encrypt the JSON archive. For plain text, leave both fields blank and confirm the warning. Anyone with the file can read the included credentials. Clear both the passwords and key contents options to export without credentials.

**Import** adds copies with unique names and leaves the active target unchanged. Review the destinations before activating them. On **OK**, embedded keys are written to new, user-only files under %LOCALAPPDATA%\SuessLabs\VsLinuxDebugger\Keys. Removing a profile leaves the key file in place. For archives without embedded keys, check the local key paths before deploying.

Plink debugging with a local profile can place the SSH password in the build folder’s generated `launch.json`. Enable **Delete launch.json after build** in General if you use Plink.

### Repository profiles

Teams can share destinations in [`linuxdbg.config`](docs/linuxdbg.config.example). Each developer supplies their own credentials.

1. Copy the [example](docs/linuxdbg.config.example) to `linuxdbg.config` and edit the targets. The extension uses the first file it finds beside the startup project, beside the solution, or at the startup project’s nearest Git root. If no startup project is selected, the Git search starts beside the solution. Files are never merged.
2. In **Manage Profiles**, create a local profile matching each `credentialProfile` you use. For example, **Development** uses the local profile **Raspberry Pi**. Configure the local password or private key, key passphrase and SSH adapter. Each developer can use a different key file.
3. Select **Extensions > Linux Debugger > Active Profile > [Repo] Development**. Review the SSH destination, credential source and remote paths before approving. Deployment replaces files in the remote project's upload directory.

Repository targets appear as read-only entries in the manager. Edit the JSON to change them. The extension rereads it when opening the menu or manager and before deployment. Approval lasts only for the open solution and is requested again when the configuration changes. Repository targets stay out of local exports. Their temporary debugger launch files are written under the Windows user’s local application data directory and removed after launch.

Use `schemaVersion` 1 and a nonempty `profiles` array. Each entry requires a unique `name`, `hostIp` (IP address or hostname), `userName` and `credentialProfile`. The credential reference matches a local name case-insensitively. The local profile’s host, user and remote folders are ignored.

* Optional connection fields are `hostPort` (default 22) and `userGroupName`.
* Optional remote settings are `remoteDeployBasePath` (default `./VSLinuxDbg`), `remoteDotNetPath` (default `dotnet`), `remoteVsDbgRootPath` (default `~/.vs-debugger`), `remoteDebugDisplayGui` (default false) and `remoteDebugDisplayNumber` (default `:0`).
* A saved solution choice takes precedence over the optional `defaultProfile`, which must name a repository target. Without either, the global selection applies. Renaming a repository target or moving its config file changes its ID and requires reselection.
* Missing credentials stop deployment. Create the referenced local profile or correct the reference. Unknown or duplicate fields, passwords, key paths and key contents are rejected. Keep profile exports out of source control.

### Manually Attaching (for GUI apps)

For GUI projects, you can use **Build and Deploy** and then manually attach to the process via SSH by using Visual Studio's built-in tool

1. Deploy to remote machine via
   1. Extensions > Linux Debugger > **"Build and Deploy"**
2. Run GUI app on remote machine
   1. `dotnet MyGuiApp.dll`
3. Debug > **"Attach to Process.."**
4. Connection Type: **SSH**
5. Connection Target: **(Remote machine's IP)**
6. (Select process)
7. Click, **Attach**
8. Check, **"Managed (.NET Core for Unix)"**
9. Click, **OK**

This will save you 1.5 minutes on every build of manual uploading and updating rights via `chown -R`.

### Manually Attaching (for Command line apps)

For CLI projects, you can use **Build and Deploy** and then manually attach to the process via SSH by using Visual Studio's built-in tool (similar to above).

You may have to manually interrupt your app via `Console.ReadLine();` high-up in your entry-point (i.e. `main()`).

1. Deploy to remote machine via
   1. Extensions > Linux Debugger > **"Build and Deploy"**
2. Run your CLI app on remote machine
   1. `dotnet MyCliApp.dll`
3. Debug > **"Attach to Process.."**
   1. Connection Type: **SSH**
   2. Connection Target: **(Remote machine's IP)**
   3. (Select process)
   4. Click, **Attach**
   5. Check, **"Managed (.NET Core for Unix)"**
   6. Click, **OK**
4. Continue your application, if using a manual interrupt (i.e. `Console.ReadLine();`)

This will save you 1.5 minutes on every build of manual uploading and updating rights via `chown -R`.

## How To Generate Private Key (optional)

The following steps are options if you wish to use an SSH Private Key. These steps were written for Windows 10, however, on Linux the steps are similar.

1. Open PowerShell:
2. **Generate key** (_with old PEM format_)
   1. `ssh-keygen -m PEM -t rsa -b 4096`
   2. In the future, we'll be able to use `ssh-keygen`.. just not yet.
3. Set output name (_default is okay for basic setups_)
4. Input a passphrase for the key _(OPTIONAL)_
5. Windows will now generate your RSA public/private key pair.
   1. Default location: `%UserProfile%\.ssh` (WINOWS)
   2. The public key will be stored as `id_rsa.pub` in the directory
6. **Upload the public key** to your remote machine
   1. Navigate to folder, `~/.ssh/` on Linux device
   2. If `~/.ssh/authorized_keys` exists, append the contents of `id_rsa.pub` to the next line.
   3. If it does not exist, simply upload `id_rsa.pub` and rename it to, `authorized_keys`
7. DONE!

## Used By

* [SuessLabs](https://suesslabs.com) and [Xeno Innovations](https://xenoinc.com)
* [Wilderness Labs](https://github.com/WildernessLabs)
* [Omnicell, Inc.](https://omnicell.com)

_Want your name added? Reach out to us_

## Future Features

* [ ] **Debugging:** Launching of GUI apps for remote debugging
* [ ] **Debugging:** PLink using PPK instead of manual password
* [x] **Options Window:** Multiple remote profile management
* [ ] **Options Window:** SSH PPK generator assistant tool

## Developers Wanted

Contributors and Q/A are welcomed!

To contribute, please pick off an item from the project or issue page. We'd love to hear your enhancement ideas as well.

## References

* [PuTTY PLink](http://www.chiark.greenend.org.uk/~sgtatham/putty/download.html)
* [Extension Docs](https://docs.microsoft.com/en-us/visualstudio/extensibility/creating-a-settings-category?view=vs-2022)
* [Extension Sample](https://github.com/microsoft/VSSDK-Extensibility-Samples/tree/master/Options)
* [Offroad Debugging](https://github.com/Microsoft/MIEngine/wiki/Offroad-Debugging-of-.NET-Core-on-Linux---OSX-from-Visual-Studio)


_Copyright 2024 Xeno Innovations, Inc._
