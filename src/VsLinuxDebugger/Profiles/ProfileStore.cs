using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VsLinuxDebugger.Profiles
{
  internal sealed class ProfileSet
  {
    public Guid ActiveProfileId { get; set; }
    public List<RemoteProfile> Profiles { get; set; } = new List<RemoteProfile>();

    internal RemoteProfile Active => Profiles.Single(p => p.Id == ActiveProfileId);

    internal void Add(RemoteProfile profile)
    {
      profile.Id = Guid.NewGuid();
      string name = profile.Name.Trim();
      for (int n = 2; Profiles.Any(p => string.Equals(p.Name?.Trim(), profile.Name, StringComparison.OrdinalIgnoreCase)); n++)
        profile.Name = $"{name} ({n})";

      Profiles.Add(profile);
    }

    internal ProfileSet Copy() => new ProfileSet
    {
      ActiveProfileId = ActiveProfileId,
      Profiles = Profiles.Select(p => p.Copy()).ToList()
    };

    internal void Validate()
    {
      ValidateProfiles();
      if (Profiles.All(p => p.Id != ActiveProfileId))
        throw new InvalidDataException("Set an active profile before saving.");
    }

    internal void ValidateProfiles()
    {
      var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var profile in Profiles)
      {
        profile.Validate();
        if (!names.Add(profile.Name))
          throw new InvalidDataException($"Profile names must be unique. Rename “{profile.Name}”.");
      }
    }
  }

  internal sealed class ProfileStore
  {
    private const string FolderSuessLabs = "SuessLabs";

    private const string FolderVsLinuxDebugger = "VsLinuxDebugger";

    internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions
    {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
      WriteIndented = true
    };

    private readonly string _path;

    private byte[] _revision;

    internal ProfileStore(Func<RemoteProfile> migrate, string directory = null)
    {
      directory ??= Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FolderSuessLabs,
        FolderVsLinuxDebugger);

      Directory.CreateDirectory(directory);
      _path = Path.Combine(directory, "profiles.dat");

      if (!File.Exists(_path))
      {
        var profile = migrate();
        Commit(new ProfileSet { ActiveProfileId = profile.Id, Profiles = { profile } });
        return;
      }

      Refresh();
    }

    internal void Refresh()
    {
      var revision = File.ReadAllBytes(_path);
      if (_revision != null && _revision.SequenceEqual(revision))
        return;

      var bytes = ProtectedData.Unprotect(revision, null, DataProtectionScope.CurrentUser);
      var current = JsonSerializer.Deserialize<ProfileSet>(bytes, Json);
      if (current?.Profiles == null || current.Active == null)
        throw new InvalidDataException("The saved profile list has no active profile.");

      Current = current;
      _revision = revision;
    }

    internal ProfileSet Current { get; private set; }

    internal static void WriteAtomic(string path, byte[] bytes, bool replace)
    {
      var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
      try
      {
        File.WriteAllBytes(temp, bytes);
        if (replace)
          File.Replace(temp, path, null);
        else
          File.Move(temp, path);
      }
      finally
      {
        File.Delete(temp);
      }
    }

    /// <summary>Serializes and encrypts the provided profile set, then atomically persists it as the current revision.</summary>
    /// <remarks>
    ///   Uses a file lock to coordinate cross-process writes and performs a revision check before
    ///   writing to avoid overwriting external changes.
    /// </remarks>
    /// <param name="next">The profile set to save and set as the current in-memory state.</param>
    /// <exception cref="IOException">
    ///   Thrown when the persisted profiles have changed since the last known revision, indicating they were modified by
    ///   another Visual Studio instance.
    /// </exception>
    internal void Commit(ProfileSet next)
    {
      var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(next, Json), null, DataProtectionScope.CurrentUser);

      // Another VS instance may be editing the shared file. Never overwrite its changes.
      using var guard = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

      if (_revision != null && !_revision.SequenceEqual(File.ReadAllBytes(_path)))
        throw new IOException("Profiles changed in another Visual Studio instance. Restart this instance before editing.");

      WriteAtomic(_path, bytes, _revision != null);
      Current = next;
      _revision = bytes;
    }
  }
}
