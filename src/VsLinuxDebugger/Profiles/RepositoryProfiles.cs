using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VsLinuxDebugger.Profiles
{
  // A repository can describe a destination, but cannot supply credentials,
  // local paths, an adapter, or an ID that would shadow a local selection.
  internal sealed class RepositoryProfiles
  {
    internal const string FileName = "linuxdbg.config";
    internal static readonly RepositoryProfiles Empty = new RepositoryProfiles();

    private readonly Dictionary<Guid, string> _credentials = new Dictionary<Guid, string>();
    internal List<RemoteProfile> Targets { get; } = new List<RemoteProfile>();
    internal string Source { get; private set; }
    internal Guid? DefaultId { get; private set; }
    internal string Revision { get; private set; }

    internal static RepositoryProfiles Discover(string projectFile, string solutionFile)
    {
      var project = string.IsNullOrWhiteSpace(projectFile) ? null : Path.GetDirectoryName(projectFile);
      var solution = string.IsNullOrWhiteSpace(solutionFile) ? null : Path.GetDirectoryName(solutionFile);
      foreach (var directory in new[] { project, solution }.Where(d => !string.IsNullOrEmpty(d)).Distinct())
      {
        var path = Path.Combine(directory, FileName);
        if (File.Exists(path))
          return Load(path);
      }

      var start = project ?? solution;
      if (!string.IsNullOrEmpty(start))
      {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
        {
          var git = Path.Combine(dir.FullName, ".git");
          if (!Directory.Exists(git) && !File.Exists(git))
            continue;

          var path = Path.Combine(dir.FullName, FileName);
          return File.Exists(path) ? Load(path) : Empty;
        }
      }
      return Empty;
    }

    private static RepositoryProfiles Load(string path)
    {
      try
      {
        using var file = File.OpenRead(path);
        if (file.Length > 256 * 1024)
          throw new InvalidDataException("The file exceeds 256 KB.");

        using var reader = new StreamReader(file);
        var json = reader.ReadToEnd();
        using var document = JsonDocument.Parse(json);
        using var hash = SHA256.Create();
        var result = new RepositoryProfiles
        {
          Source = Path.GetFullPath(path),
          Revision = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(json)))
        };

        var root = document.RootElement;
        foreach (var field in Fields(root))
          if (field.Name != "schemaVersion" && field.Name != "defaultProfile" && field.Name != "profiles")
            throw new InvalidDataException($"Unknown setting “{field.Name}”.");

        if (!root.TryGetProperty("schemaVersion", out var version) || version.GetInt32() != 1)
          throw new InvalidDataException("Expected schemaVersion 1.");
        if (!root.TryGetProperty("profiles", out var profiles) || profiles.GetArrayLength() == 0)
          throw new InvalidDataException("Define at least one profile.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in profiles.EnumerateArray())
        {
          var target = new RemoteProfile { HostIp = null, UserName = null };
          string credentials = null;
          foreach (var field in Fields(entry))
          {
            var value = field.Value;
            switch (field.Name)
            {
              case "name": target.Name = value.GetString(); break;
              case "credentialProfile": credentials = value.GetString(); break;
              case "hostIp": target.HostIp = value.GetString(); break;
              case "hostPort": target.HostPort = value.GetInt32(); break;
              case "userName": target.UserName = value.GetString(); break;
              case "userGroupName": target.UserGroupName = value.GetString(); break;
              case "remoteDeployBasePath": target.RemoteDeployBasePath = value.GetString(); break;
              case "remoteDotNetPath": target.RemoteDotNetPath = value.GetString(); break;
              case "remoteVsDbgRootPath": target.RemoteVsDbgRootPath = value.GetString(); break;
              case "remoteDebugDisplayGui": target.RemoteDebugDisplayGui = value.GetBoolean(); break;
              case "remoteDebugDisplayNumber": target.RemoteDebugDisplayNumber = value.GetString(); break;
              default: throw new InvalidDataException($"Unsupported profile field “{field.Name}”. Keep credentials in a local profile.");
            }
          }

          target.Validate();
          if (!names.Add(target.Name))
            throw new InvalidDataException($"Duplicate profile “{target.Name}”.");
          if (string.IsNullOrWhiteSpace(credentials) || credentials.Any(char.IsControl))
            throw new InvalidDataException($"Set credentialProfile for “{target.Name}”.");

          // The solution remembers the same target across reordering and edits.
          // The separate revision above invalidates approval when contents change.
          var identity = result.Source.ToUpperInvariant() + "\n" + target.Name.ToUpperInvariant();
          target.Id = new Guid(hash.ComputeHash(Encoding.UTF8.GetBytes(identity)).Take(16).ToArray());
          result._credentials.Add(target.Id, credentials.Trim());
          result.Targets.Add(target);
        }

        if (root.TryGetProperty("defaultProfile", out var name))
        {
          var selected = result.Targets.FirstOrDefault(t => string.Equals(t.Name, name.GetString(), StringComparison.OrdinalIgnoreCase));
          result.DefaultId = selected?.Id ?? throw new InvalidDataException("defaultProfile must name a repository profile.");
        }
        return result;
      }
      catch (Exception ex) when (ex is JsonException || ex is InvalidDataException ||
        ex is InvalidOperationException || ex is FormatException)
      {
        throw new InvalidDataException($"Check {path}\n{ex.Message}", ex);
      }
    }

    private static IEnumerable<JsonProperty> Fields(JsonElement item)
    {
      var seen = new HashSet<string>(StringComparer.Ordinal);
      foreach (var property in item.EnumerateObject())
      {
        if (!seen.Add(property.Name) || property.Value.ValueKind == JsonValueKind.Null)
          throw new InvalidDataException($"Duplicate or null field “{property.Name}”.");
        yield return property;
      }
    }

    internal string CredentialName(Guid id) => _credentials.TryGetValue(id, out var name) ? name : null;

    internal RemoteProfile CredentialsFor(Guid id, ProfileSet local)
    {
      string name = CredentialName(id);
      return local.Profiles.SingleOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidDataException($"Create a local profile named “{name}” in Manage Profiles or change credentialProfile in {Source}.");
    }

    internal static RemoteProfile Bind(RemoteProfile target, RemoteProfile credentials)
    {
      // Only the deployment snapshot receives the local authentication material.
      var copy = target.Copy();
      copy.UserPass = credentials.UserPass;
      copy.UserPrivateKeyEnabled = credentials.UserPrivateKeyEnabled;
      copy.UserPrivateKeyPath = credentials.UserPrivateKeyPath;
      copy.UserPrivateKeyPassword = credentials.UserPrivateKeyPassword;
      copy.UseSSHExeEnabled = credentials.UseSSHExeEnabled;
      return copy;
    }
  }
}
