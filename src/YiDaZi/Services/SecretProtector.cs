using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace YiDaZi.Services;

public sealed class SecretProtector
{
    private const uint CryptProtectUiForbidden = 0x1;

    public string Protect(string secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return string.Empty;
        }

        var plainBytes = Encoding.UTF8.GetBytes(secret);
        var protectedBytes = Transform(plainBytes, protect: true);
        return Convert.ToBase64String(protectedBytes);
    }

    public string Unprotect(string protectedSecret)
    {
        if (string.IsNullOrWhiteSpace(protectedSecret))
        {
            return string.Empty;
        }

        try
        {
            var protectedBytes = Convert.FromBase64String(protectedSecret);
            var plainBytes = Transform(protectedBytes, protect: false);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (Exception exception) when (
            exception is FormatException or Win32Exception or CryptographicException)
        {
            return string.Empty;
        }
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inputHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
        var inputBlob = new DataBlob
        {
            DataLength = input.Length,
            DataPointer = inputHandle.AddrOfPinnedObject()
        };

        DataBlob outputBlob = default;
        var descriptionPointer = IntPtr.Zero;

        try
        {
            var succeeded = protect
                ? CryptProtectData(
                    ref inputBlob,
                    null,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out outputBlob)
                : CryptUnprotectData(
                    ref inputBlob,
                    out descriptionPointer,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out outputBlob);

            if (!succeeded)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var result = new byte[outputBlob.DataLength];
            Marshal.Copy(outputBlob.DataPointer, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (outputBlob.DataPointer != IntPtr.Zero)
            {
                LocalFree(outputBlob.DataPointer);
            }

            if (descriptionPointer != IntPtr.Zero)
            {
                LocalFree(descriptionPointer);
            }

            inputHandle.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int DataLength;
        public IntPtr DataPointer;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        out IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

