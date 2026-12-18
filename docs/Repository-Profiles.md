# Repository Profiles

Teams can share destinations in [`linuxdbg.config`](docs/linuxdbg.config.example). Each developer supplies their own credentials.

## Usage

1. Copy the [example](linuxdbg.config.example) to `linuxdbg.config` and edit the targets.
   * The extension uses the first file it finds beside the startup project, beside the solution, or at the startup project's nearest Git root.
   * If no startup project is selected, the Git search starts beside the solution. Files are never merged.
2. In **Manage Profiles**, create a local profile matching each `credentialProfile` you use.
   * For example, **Development** uses the local profile **Raspberry Pi**.
   * Configure the local password or private key, key passphrase and SSH adapter.
   * Each developer can use a different key file.
3. Select **Extensions > Linux Debugger > Active Profile > [Repo] Development**.
   * Review the SSH destination, credential source and remote paths before approving.
   * Deployment replaces files in the remote project's upload directory.

## Overview

Repository targets appear as read-only entries in the manager. Edit the JSON to change them. The extension rereads it when opening the menu or manager and before deployment. Approval lasts only for the open solution and is requested again when the configuration changes. Repository targets stay out of local exports. Their temporary debugger launch files are written under the Windows user's local application data directory and removed after launch.

## Inside the Config

Use `schemaVersion` 1 and a nonempty `profiles` array. Each entry requires a unique `name`, `hostIp` (IP address or hostname), `userName` and `credentialProfile`. The credential reference matches a local name case-insensitively. The local profile's host, user and remote folders are ignored.

* Optional connection fields are `hostPort` (default 22) and `userGroupName`.
* Optional remote settings are `remoteDeployBasePath` (default `./VSLinuxDbg`), `remoteDotNetPath` (default `dotnet`), `remoteVsDbgRootPath` (default `~/.vs-debugger`), `remoteDebugDisplayGui` (default false) and `remoteDebugDisplayNumber` (default `:0`).
* A saved solution choice takes precedence over the optional `defaultProfile`, which must name a repository target. Without either, the global selection applies. Renaming a repository target or moving its config file changes its ID and requires reselection.
* Missing credentials stop deployment. Create the referenced local profile or correct the reference. Unknown or duplicate fields, passwords, key paths and key contents are rejected. Keep profile exports out of source control.
