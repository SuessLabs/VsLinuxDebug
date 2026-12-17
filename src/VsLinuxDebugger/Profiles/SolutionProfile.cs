using System;
using System.IO;
using System.Linq;

namespace VsLinuxDebugger.Profiles
{
  // One instance per solution. Only the stable profile ID belongs in the .suo.
  internal sealed class SolutionProfile
  {
    internal Guid? Id { get; set; }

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
      if (!Id.HasValue)
        return set.Active;

      return set.Profiles.SingleOrDefault(p => p.Id == Id.Value && p.Id != Guid.Empty);
    }

    internal void Commit(ProfileStore store, ProfileSet draft)
    {
      // The manager edits a solution-specific copy. Preserve the global selection
      // unless the user also removed that profile from the shared list.
      var shared = draft.Copy();
      var global = store.Current.ActiveProfileId;
      if (shared.Profiles.Any(p => p.Id == global))
        shared.ActiveProfileId = global;

      store.Commit(shared);
      Id = draft.ActiveProfileId;
    }
  }
}
