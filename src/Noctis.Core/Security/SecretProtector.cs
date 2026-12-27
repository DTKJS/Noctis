using System.Runtime.InteropServices;
using System.Text;

namespace Noctis.Core.Security;

/// <summary>
/// Encrypts sensitive API keys at rest using Windows DPAPI (CurrentUser scope).
/// Encrypted values are bound to the current Windows user account and machine,
/// so a copied settings.json cannot be decrypted on another computer or account.
/// </summary>
public static class SecretProtector
{
    private const string Prefix = "dpapi:";
    private const uint CryptProtectUiForbidden = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        uint dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        uint dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static bool IsProtected(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Protect(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return string.Empty;

        if (IsProtected(plainText))
            return plainText;

        if (!OperatingSystem.IsWindows())
            return plainText;

        byte[] inputBytes = Encoding.UTF8.GetBytes(plainText);
        var inBlob = new DataBlob();
        var outBlob = new DataBlob();

        try
        {
            inBlob.cbData = inputBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(inputBytes.Length);
            Marshal.Copy(inputBytes, 0, inBlob.pbData, inputBytes.Length);

            if (!CryptProtectData(ref inBlob, "NoctisApiSecret", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return plainText;

            byte[] encrypted = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, encrypted, 0, outBlob.cbData);
            return Prefix + Convert.ToBase64String(encrypted);
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero)
            {
                // Wipe plaintext copy from unmanaged heap before freeing
                Marshal.Copy(new byte[inBlob.cbData], 0, inBlob.pbData, inBlob.cbData);
                Marshal.FreeHGlobal(inBlob.pbData);
            }
            if (outBlob.pbData != IntPtr.Zero)
                LocalFree(outBlob.pbData);
        }
    }

    public static string Unprotect(string? storedValue)
    {
        if (string.IsNullOrWhiteSpace(storedValue))
            return string.Empty;

        // Seamlessly support migrating legacy plaintext values saved before DPAPI was added
        if (!IsProtected(storedValue))
            return storedValue;

        if (!OperatingSystem.IsWindows())
            return string.Empty;

        byte[] encryptedBytes;
        try
        {
            encryptedBytes = Convert.FromBase64String(storedValue[Prefix.Length..]);
        }
        catch (FormatException)
        {
            return string.Empty;
        }

        if (encryptedBytes.Length == 0)
            return string.Empty;

        var inBlob = new DataBlob();
        var outBlob = new DataBlob();

        try
        {
            inBlob.cbData = encryptedBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(encryptedBytes.Length);
            Marshal.Copy(encryptedBytes, 0, inBlob.pbData, encryptedBytes.Length);

            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return string.Empty;

            byte[] plainBytes = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
            return Encoding.UTF8.GetString(plainBytes);
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero)
                Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero)
            {
                Marshal.Copy(new byte[outBlob.cbData], 0, outBlob.pbData, outBlob.cbData);
                LocalFree(outBlob.pbData);
            }
        }
    }
}
