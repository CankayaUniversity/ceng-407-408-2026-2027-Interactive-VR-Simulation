using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Windows DPAPI secret store sharing %LOCALAPPDATA%\Cengaverler\Secrets\<provider>.key with the scene engine.
    public sealed class DpapiSecretStore : ISecretStore
    {
        const int CryptProtectUiForbidden = 0x1;
        readonly string folder;

        public DpapiSecretStore(string folder = null)
        {
            this.folder = string.IsNullOrWhiteSpace(folder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "Secrets")
                : Path.GetFullPath(folder);
        }

        public string Read(string provider)
        {
            var path = FilePath(provider);
            try
            {
                if (!File.Exists(path)) return null;
                var raw = File.ReadAllBytes(path);
                if (raw.Length == 0) return null;
                var text = Encoding.UTF8.GetString(Protect(raw, Entropy(provider), false));
                return text.Length == 0 ? null : text;
            }
            catch (Exception) { return null; }
        }

        public void Write(string provider, string key)
        {
            var path = FilePath(provider);
            var cleaned = key?.Trim() ?? "";
            if (cleaned.Length == 0) { if (File.Exists(path)) File.Delete(path); return; }
            var raw = Encoding.UTF8.GetBytes(cleaned);
            AtomicFile.WriteAllBytes(path, Protect(raw, Entropy(provider), true));
        }

        public void Delete(string provider)
        {
            var path = FilePath(provider);
            if (File.Exists(path)) File.Delete(path);
        }

        string FilePath(string provider) => Path.Combine(folder, CheckProvider(provider) + ".key");

        static string CheckProvider(string provider)
        {
            if (provider != "gemini" && provider != "claude")
                throw new ArgumentException("Unknown secret provider.", nameof(provider));
            return provider;
        }

        static byte[] Entropy(string provider) => Encoding.UTF8.GetBytes("Cengaverler/" + provider + "-key/v1");

        static byte[] Protect(byte[] data, byte[] entropy, bool protect)
        {
            var inPtr = IntPtr.Zero;
            var entPtr = IntPtr.Zero;
            var output = default(DATA_BLOB);
            try
            {
                inPtr = Marshal.AllocHGlobal(data.Length);
                if (data.Length > 0) Marshal.Copy(data, 0, inPtr, data.Length);
                entPtr = Marshal.AllocHGlobal(entropy.Length);
                if (entropy.Length > 0) Marshal.Copy(entropy, 0, entPtr, entropy.Length);
                var src = new DATA_BLOB { cbData = data.Length, pbData = inPtr };
                var ent = new DATA_BLOB { cbData = entropy.Length, pbData = entPtr };
                bool ok = protect
                    ? CryptProtectData(ref src, null, ref ent, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output)
                    : CryptUnprotectData(ref src, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output);
                if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
                var result = new byte[output.cbData];
                if (output.cbData > 0) Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                if (inPtr != IntPtr.Zero) Marshal.FreeHGlobal(inPtr);
                if (entPtr != IntPtr.Zero) Marshal.FreeHGlobal(entPtr);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string szDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr LocalFree(IntPtr hMem);
    }
}
