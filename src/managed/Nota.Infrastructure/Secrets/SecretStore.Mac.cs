// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The macOS login keychain: a generic password with service "Nota" and the given account, set
// and read through Security.framework, so the secret never appears on a command line. It shows
// in Keychain Access under "Nota".

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Nota.Infrastructure;

[SupportedOSPlatform("macos")]
internal sealed class MacKeychain : ISecretBackend
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ErrSecSuccess = 0;

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(IntPtr keychainOrArray,
        uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        out uint passwordLength, out IntPtr passwordData, out IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(IntPtr keychain,
        uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        uint passwordLength, byte[] passwordData, IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainItemModifyAttributesAndData(IntPtr itemRef, IntPtr attrList, uint length, byte[] data);

    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(IntPtr itemRef);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr cf);

    private static readonly byte[] ServiceName = Encoding.UTF8.GetBytes(SecretStore.Service);

    private static int Find(string account, out uint length, out IntPtr data, out IntPtr item)
    {
        var name = Encoding.UTF8.GetBytes(account);
        return SecKeychainFindGenericPassword(IntPtr.Zero, (uint)ServiceName.Length, ServiceName,
            (uint)name.Length, name, out length, out data, out item);
    }

    public string? Read(string account)
    {
        if (Find(account, out var length, out var data, out var item) != ErrSecSuccess) return null;
        try
        {
            if (data == IntPtr.Zero || length == 0) return null;
            var bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data);
            if (item != IntPtr.Zero) CFRelease(item);
        }
    }

    public bool Write(string account, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        if (Find(account, out _, out var data, out var item) == ErrSecSuccess)
        {
            try { return SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)bytes.Length, bytes) == ErrSecSuccess; }
            finally
            {
                if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data);
                if (item != IntPtr.Zero) CFRelease(item);
            }
        }
        var name = Encoding.UTF8.GetBytes(account);
        return SecKeychainAddGenericPassword(IntPtr.Zero, (uint)ServiceName.Length, ServiceName,
            (uint)name.Length, name, (uint)bytes.Length, bytes, IntPtr.Zero) == ErrSecSuccess;
    }

    public void Delete(string account)
    {
        if (Find(account, out _, out var data, out var item) != ErrSecSuccess) return;
        if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data);
        if (item == IntPtr.Zero) return;
        SecKeychainItemDelete(item);
        CFRelease(item);
    }
}
