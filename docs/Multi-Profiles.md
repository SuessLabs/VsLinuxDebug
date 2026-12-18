# Multiple Profiles

On first use, the extension copies the existing SSH and remote debugger settings into **Default**. Visual Studio 2022 and 2026 share the Windows user's protected profile file at `%LOCALAPPDATA%\SuessLabs\VsLinuxDebugger\profiles.dat`. The first instance to initialize the file supplies the original settings. Local Plink and build preferences remain under **General**.

## Active Profile

**Active Profile** applies to the current solution. Visual Studio saves the profile ID in your local `.suo` file. Renaming a profile keeps the association. With no solution open, your choice sets the global default. A new solution starts with that default and remembers the target you select or use for deployment.

If the saved profile is missing, deployment pauses and opens **Manage Profiles**. Select a replacement, click **Set as Active Profile**, then **OK** to continue. **Cancel** stops the operation before building or connecting.

## Duplicating a Profile

**Duplicate** copies a profile, including its credentials. Selecting a row only changes the editor. **Cancel** discards edits. Choose another active profile before removing the current solution's target. At least one profile must remain.

## Exporting Profiles

**Export** lets you choose profiles, key paths, passwords (including key passphrases), and the contents of enabled SSH keys. All are checked by default. Enter a passphrase of at least 12 characters to encrypt the JSON archive. For plain text, leave both fields blank and confirm the warning. Anyone with the file can read the included credentials. Clear both the passwords and key contents options to export without credentials.

## Importing Profiles

**Import** adds copies with unique names and leaves the active target unchanged. Review the destinations before activating them. On **OK**, embedded keys are written to new, user-only files under `%LOCALAPPDATA%\SuessLabs\VsLinuxDebugger\Keys`. Removing a profile leaves the key file in place. For archives without embedded keys, check the local key paths before deploying.

Plink debugging with a local profile can place the SSH password in the build folder's generated `launch.json`. Enable **Delete launch.json after build** in General if you use Plink.
