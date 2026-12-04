// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Windows Credential Manager (advapi32 CredRead / CredWrite / CredDelete): a generic
// credential named "Nota:<account>", kept for this user on this computer and encrypted by
// Windows. It shows in Control Panel ▸ Credential Manager ▸ Windows Credentials.
// The assembly disables runtime marshalling, so the calls are source-generated
// [LibraryImport]s over a blittable CREDENTIALW with raw pointers.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Nota.Infrastructure;

[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsCredentials : ISecretBackend
{
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public char* TargetName;
        public char* Comment;
        public long LastWritten;   // FILETIME
        public int CredentialBlobSize;
        public byte* CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public char* TargetAlias;
        public char* UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, int type, int flags, out IntPtr credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(Credential* credential, int flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, int type, int flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredFree")]
    private static partial void CredFree(IntPtr buffer);

    private static string Target(string account) => $"{SecretStore.Service}:{account}";

    public string? Read(string account)
    {
        if (!CredRead(Target(account), CredTypeGeneric, 0, out var ptr)) return null;
        try
        {
            var cred = (Credential*)ptr;
            if (cred->CredentialBlob == null || cred->CredentialBlobSize <= 0) return null;
            return Encoding.UTF8.GetString(cred->CredentialBlob, cred->CredentialBlobSize);
        }
        finally { CredFree(ptr); }
    }

    public bool Write(string account, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        try
        {
            fixed (char* target = Target(account))
            fixed (char* user = account)
            fixed (byte* blob = bytes)
            {
                var cred = new Credential
                {
                    Type = CredTypeGeneric,
                    TargetName = target,
                    CredentialBlobSize = bytes.Length,
                    CredentialBlob = blob,
                    Persist = CredPersistLocalMachine,
                    UserName = user,
                };
                return CredWrite(&cred, 0);
            }
        }
        finally { Array.Clear(bytes); }
    }

    public bool Delete(string account) =>
        CredDelete(Target(account), CredTypeGeneric, 0) || Read(account) is null;
}
