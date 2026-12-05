// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The macOS login keychain: a generic password with service "Nota" and the given account, set
// and read through Security.framework, so the secret never appears on a command line. It shows
// in Keychain Access under "Nota". The assembly disables runtime marshalling, so the calls are
// source-generated [LibraryImport]s over raw pointers.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Nota.Infrastructure;

[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacKeychain : ISecretBackend
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ErrSecSuccess = 0;
    private const int ErrSecItemNotFound = -25300;

    [LibraryImport(Security)]
    private static partial int SecKeychainFindGenericPassword(IntPtr keychainOrArray,
        uint serviceNameLength, byte* serviceName, uint accountNameLength, byte* accountName,
        uint* passwordLength, IntPtr* passwordData, IntPtr* itemRef);

    [LibraryImport(Security)]
    private static partial int SecKeychainAddGenericPassword(IntPtr keychain,
        uint serviceNameLength, byte* serviceName, uint accountNameLength, byte* accountName,
        uint passwordLength, byte* passwordData, IntPtr* itemRef);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemModifyAttributesAndData(IntPtr itemRef, IntPtr attrList, uint length, byte* data);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemDelete(IntPtr itemRef);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(IntPtr cf);

    private static readonly byte[] ServiceName = Encoding.UTF8.GetBytes(SecretStore.Service);

    private static int Find(string account, out uint length, out IntPtr data, out IntPtr item)
    {
        var name = Encoding.UTF8.GetBytes(account);
        uint len = 0;
        IntPtr d = IntPtr.Zero, i = IntPtr.Zero;
        int status;
        fixed (byte* service = ServiceName)
        fixed (byte* acc = name)
            status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)ServiceName.Length, service,
                (uint)name.Length, acc, &len, &d, &i);
        (length, data, item) = (len, d, i);
        return status;
    }

    private static void Release(IntPtr data, IntPtr item)
    {
        if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data);
        if (item != IntPtr.Zero) CFRelease(item);
    }

    public string? Read(string account)
    {
        if (Find(account, out var length, out var data, out var item) != ErrSecSuccess) return null;
        try
        {
            return data == IntPtr.Zero || length == 0 ? null : Encoding.UTF8.GetString((byte*)data, (int)length);
        }
        finally { Release(data, item); }
    }

    public bool Write(string account, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        try
        {
            fixed (byte* password = bytes)
            {
                if (Find(account, out _, out var data, out var item) == ErrSecSuccess)
                {
                    try { return SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)bytes.Length, password) == ErrSecSuccess; }
                    finally { Release(data, item); }
                }
                var name = Encoding.UTF8.GetBytes(account);
                fixed (byte* service = ServiceName)
                fixed (byte* acc = name)
                    return SecKeychainAddGenericPassword(IntPtr.Zero, (uint)ServiceName.Length, service,
                        (uint)name.Length, acc, (uint)bytes.Length, password, null) == ErrSecSuccess;
            }
        }
        finally { Array.Clear(bytes); }
    }

    public bool Delete(string account)
    {
        int status = Find(account, out _, out var data, out var item);
        if (status == ErrSecItemNotFound) return true;
        if (status != ErrSecSuccess) return false;
        try { return item != IntPtr.Zero && SecKeychainItemDelete(item) == ErrSecSuccess; }
        finally { Release(data, item); }
    }
}
