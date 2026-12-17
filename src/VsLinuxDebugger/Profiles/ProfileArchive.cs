using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace VsLinuxDebugger.Profiles
{
  internal sealed class ProfileArchive
  {
    public byte[] EncryptedProfiles { get; set; }
    public byte[] Nonce { get; set; }
    public Dictionary<Guid, byte[]> PrivateKeys { get; set; }
    public List<RemoteProfile> Profiles { get; set; }
    public byte[] Salt { get; set; }
    public int SchemaVersion { get; set; }

    internal static byte[] Export(IEnumerable<RemoteProfile> selection, bool paths, bool passwords, bool keys, string password)
    {
      var data = new ProfileArchive { SchemaVersion = 1, Profiles = selection.Select(p => p.Copy()).ToList() };
      if (data.Profiles.Count == 0)
        throw new InvalidDataException("Select at least one profile.");

      foreach (var p in data.Profiles)
      {
        p.Validate();
        if (keys && p.UserPrivateKeyEnabled)
        {
          if (string.IsNullOrEmpty(p.UserPrivateKeyPath) || new FileInfo(p.UserPrivateKeyPath).Length > 65536)
            throw new InvalidDataException($"Check the private key file for {p.Name}.");

          var bytes = File.ReadAllBytes(p.UserPrivateKeyPath);
          ValidateKey(bytes);
          data.PrivateKeys ??= new Dictionary<Guid, byte[]>();
          data.PrivateKeys.Add(p.Id, bytes);
        }

        if (!paths)
          p.UserPrivateKeyPath = null;

        if (!passwords)
          p.UserPass = p.UserPrivateKeyPassword = null;
      }

      var content = JsonSerializer.SerializeToUtf8Bytes(data, ProfileStore.Json);
      if ((!passwords && !keys) || string.IsNullOrEmpty(password))
        return content;

      if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
        throw new InvalidDataException("Use an export passphrase of at least 12 characters.");

      var envelope = new ProfileArchive { SchemaVersion = 1, Salt = new byte[16], Nonce = new byte[12] };
      using var rng = RandomNumberGenerator.Create();
      rng.GetBytes(envelope.Salt);
      rng.GetBytes(envelope.Nonce);
      envelope.EncryptedProfiles = envelope.Crypt(content, password, true);

      return JsonSerializer.SerializeToUtf8Bytes(envelope, ProfileStore.Json);
    }

    internal static ProfileArchive Parse(byte[] json)
    {
      var data = JsonSerializer.Deserialize<ProfileArchive>(json, ProfileStore.Json);
      if (data?.SchemaVersion != 1)
        throw new InvalidDataException("Unsupported profile format.");

      return data;
    }

    // Never restore a key to a path supplied by an archive.
    internal static void RestoreKey(string path, byte[] key)
    {
      var security = new FileSecurity();
      security.SetAccessRuleProtection(true, false);
      security.AddAccessRule(
        new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,
        FileSystemRights.FullControl,
        AccessControlType.Allow));

      Directory.CreateDirectory(Path.GetDirectoryName(path));
      using var file = new FileStream(
        path,
        FileMode.CreateNew,
        FileSystemRights.Write,
        FileShare.None,
        bufferSize: 4096,
        FileOptions.None,
        security);

      file.Write(key, 0, key.Length);
    }

    internal ProfileArchive Open(string password)
    {
      var data = EncryptedProfiles == null ? this : Parse(Crypt(EncryptedProfiles, password, false));
      if (data.Profiles == null ||
          data.Profiles.Count == 0 ||
          data.Profiles.Any(p => p == null) ||
          data.Profiles.Select(p => p.Id).Distinct().Count() != data.Profiles.Count)
      {
        throw new InvalidDataException("Expected profiles with distinct IDs.");
      }

      foreach (var profile in data.Profiles)
        profile.Validate();

      if (data.PrivateKeys != null)
        foreach (var key in data.PrivateKeys.Values)
          ValidateKey(key);

      return data;
    }

    private static void ValidateKey(byte[] key)
    {
      if (key == null ||
          key.Length > 65536 ||
          !Encoding.ASCII.GetString(key).StartsWith("-----BEGIN ", StringComparison.Ordinal) ||
          !Encoding.ASCII.GetString(key).Contains("PRIVATE KEY-----"))
      {
        throw new InvalidDataException("Expected an OpenSSH or PEM private key (up to 64 KB).");
      }
    }

    /// <summary>
    ///   Encrypts or decrypts a byte sequence using AES-GCM with a key derived from the provided passphrase.</summary>
    /// <remarks>
    ///   Uses PBKDF2 (SHA-256, 600,000 iterations) to derive a 256-bit key and AES-GCM with a 128-bit authentication tag.
    ///
    ///   Version 1 fixes the KDF and cipher parameters. Authenticate the entire selection,
    ///   including the destination hosts, when the user chooses encryption.
    /// </remarks>
    /// <param name="input">Data to encrypt or decrypt.</param>
    /// <param name="password">Passphrase used to derive the encryption key.</param>
    /// <param name="encrypt"><see langword="true"/> to encrypt; <see langword="false"/> to decrypt and authenticate.</param>
    /// <returns>The transformed data: ciphertext (with authentication tag) when encrypting, or plaintext when decrypting.</returns>
    /// <exception cref="InvalidDataException">
    ///   Thrown when the passphrase is missing, encryption parameters are invalid, or authentication fails because the
    ///   passphrase is incorrect or the data is corrupted.
    /// </exception>
    private byte[] Crypt(byte[] input, string password, bool encrypt)
    {
      if (Salt?.Length != 16 || Nonce?.Length != 12 || string.IsNullOrEmpty(password))
        throw new InvalidDataException("An export passphrase and valid encryption parameters are required.");

      using var kdf = new Rfc2898DeriveBytes(password, Salt, 600000, HashAlgorithmName.SHA256);

      var cipher = new GcmBlockCipher(new AesEngine());
      cipher.Init(encrypt, new AeadParameters(new KeyParameter(kdf.GetBytes(32)), 128, Nonce));

      var result = new byte[cipher.GetOutputSize(input.Length)];
      int offset = cipher.ProcessBytes(input, 0, input.Length, result, 0);

      try
      {
        cipher.DoFinal(result, offset);
      }
      catch (InvalidCipherTextException)
      {
        throw new InvalidDataException("Incorrect passphrase or damaged export.");
      }

      return result;
    }
  }
}
