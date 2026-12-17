using System;
using System.IO;
using System.Linq;

namespace VsLinuxDebugger.Profiles
{
  // One instance per solution. Only the stable profile ID belongs in the .suo.
  internal sealed class SolutionProfile
  {
    internal Guid? Id { get; set; }
    internal RepositoryProfiles Repository { get; set; } = RepositoryProfiles.Empty;
    private string _approval;

    internal Guid SelectedId(ProfileSet set) => Id ?? Repository.DefaultId ?? set.ActiveProfileId;

    internal bool Approve(RemoteProfile target, RemoteProfile credentials, Func<string, bool> confirm)
    {
      var token = $"{target.Id}|{Repository.Revision}|{credentials.Id}|{credentials.UserPrivateKeyEnabled}|{credentials.UseSSHExeEnabled}";
      if (_approval == token)
        return true;

      var message = $"Use local credentials from “{credentials.Name}” for this repository target?\n\n" +
        $"SSH destination: {target.UserName}@{target.HostIp} (port {target.HostPort})\n" +
        $"Upload folder: {target.RemoteDeployBasePath}\n" +
        $".NET executable: {target.RemoteDotNetPath}\nDebugger folder: {target.RemoteVsDbgRootPath}\n\n" +
        $"Profile: {target.Name}\n{Repository.Source}\n\n" +
        "Only approve destinations you trust. Deployment replaces files in the project's remote folder.";
      if (!confirm(message))
        return false;
      _approval = token;
      return true;
    }

    internal void Load(Stream stream)
    {
      using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
      var bytes = reader.ReadBytes(16);
      // A truncated selection must require a new choice, just like a deleted profile.
      Id = bytes.Length == 0 ? (Guid?)null : bytes.Length == 16 ? new Guid(bytes) : Guid.Empty;
    }

    internal void Save(Stream stream)
    {
      if (Id.HasValue)
      {
        var bytes = Id.Value.ToByteArray();
        stream.Write(bytes, 0, bytes.Length);
      }
    }

    internal RemoteProfile Resolve(ProfileSet set)
    {
      var id = SelectedId(set);
      return set.Profiles.Concat(Repository.Targets).SingleOrDefault(p => p.Id == id && id != Guid.Empty);
    }

    internal void Commit(ProfileStore store, ProfileSet draft)
    {
      // The manager edits a solution-specific copy. Preserve the global selection
      // unless the user also removed that profile from the shared list.
      var shared = draft.Copy();
      var global = store.Current.ActiveProfileId;
      if (shared.Profiles.Any(p => p.Id == global))
        shared.ActiveProfileId = global;
      else if (Repository.CredentialName(draft.ActiveProfileId) != null)
        shared.ActiveProfileId = shared.Profiles.First().Id;

      store.Commit(shared);
      Id = draft.ActiveProfileId;
    }
  }
}
