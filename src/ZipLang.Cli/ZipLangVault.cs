using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

static class ZipLangVault
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("ZLV1");
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 4 + 4 + SaltSize + NonceSize;

    public static async Task EncryptAsync(string inputPath, string outputPath, string password)
    {
        ValidatePassword(password);
        var plaintext = await File.ReadAllBytesAsync(inputPath);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        var header = new byte[HeaderSize];
        Magic.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4, 4), Iterations);
        salt.CopyTo(header, 8);
        nonce.CopyTo(header, 8 + SaltSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, header);
            var envelope = new byte[header.Length + tag.Length + ciphertext.Length];
            header.CopyTo(envelope, 0);
            tag.CopyTo(envelope, header.Length);
            ciphertext.CopyTo(envelope, header.Length + tag.Length);
            var encoded = "ZLV1." + Base64UrlEncode(envelope);
            await File.WriteAllTextAsync(outputPath, encoded, new UTF8Encoding(false));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static async Task DecryptAsync(string inputPath, string outputPath, string password)
    {
        ValidatePassword(password);
        var encoded = (await File.ReadAllTextAsync(inputPath)).Trim();
        if (!encoded.StartsWith("ZLV1.", StringComparison.Ordinal))
            throw new InvalidDataException("Không đúng định dạng ZipLang Vault (thiếu magic ZLV1).");
        byte[] envelope;
        try { envelope = Base64UrlDecode(encoded[5..]); }
        catch (FormatException) { throw new InvalidDataException("Dữ liệu Base64URL của Vault không hợp lệ."); }
        if (envelope.Length < HeaderSize + TagSize)
            throw new InvalidDataException("Gói Vault bị cắt cụt hoặc không hợp lệ.");
        var header = envelope.AsSpan(0, HeaderSize).ToArray();
        if (!header.AsSpan(0, 4).SequenceEqual(Magic))
            throw new InvalidDataException("Phiên bản ZipLang Vault không được hỗ trợ.");
        var iterations = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4, 4));
        if (iterations is < 100_000 or > 2_000_000)
            throw new InvalidDataException("Tham số KDF không hợp lệ hoặc vượt giới hạn an toàn.");
        var salt = header.AsSpan(8, SaltSize).ToArray();
        var nonce = header.AsSpan(8 + SaltSize, NonceSize).ToArray();
        var tag = envelope.AsSpan(HeaderSize, TagSize).ToArray();
        var ciphertext = envelope.AsSpan(HeaderSize + TagSize).ToArray();
        var plaintext = new byte[ciphertext.Length];
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, header);
            await File.WriteAllBytesAsync(outputPath, plaintext);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new CryptographicException("Không thể mở Vault: mật khẩu sai hoặc dữ liệu đã bị sửa đổi.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            throw new ArgumentException("Mật khẩu Vault phải có ít nhất 12 ký tự. Đặt qua ZIPLANG_VAULT_PASSWORD.");
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 += new string('=', (4 - base64.Length % 4) % 4);
        return Convert.FromBase64String(base64);
    }
}