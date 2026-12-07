using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PainelAtalhos
{
    internal static class UpdateSignature
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle, KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr PolicyCallbackData, SipClientData;
            public uint UiChoice, RevocationChecks, UnionChoice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr StateData, UrlReference;
            public uint ProviderFlags, UiContext;
            public IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr window, in Guid action, ref TrustData data);

        internal static string PublisherKey(string path)
        {
            try
            {
                // X509CertificateLoader reads certificate files, not signed PE executables.
#pragma warning disable SYSLIB0057
                using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
                return certificate.GetKeyAlgorithm() + ":" + certificate.GetPublicKeyString();
            }
            catch (CryptographicException error)
            {
                throw new InvalidDataException("O executável não tem assinatura Authenticode. Instale a próxima versão manualmente.", error);
            }
        }

        internal static void RequireSamePublisher(string installed, string candidate)
        {
            if (PublisherKey(installed) != PublisherKey(candidate))
                throw new InvalidDataException("A assinatura da atualização pertence a outro publicador.");

            var file = new FileInfo { Size = (uint)Marshal.SizeOf<FileInfo>(), Path = candidate };
            var address = Marshal.AllocHGlobal((int)file.Size);
            try
            {
                Marshal.StructureToPtr(file, address, false);
                var data = new TrustData {
                    Size = (uint)Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1,
                    File = address, StateAction = 1, ProviderFlags = 0x80
                };
                var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                try
                {
                    if (WinVerifyTrust(new IntPtr(-1), in action, ref data) != 0)
                        throw new InvalidDataException("O Windows não conseguiu validar a assinatura da atualização.");
                }
                finally
                {
                    data.StateAction = 2;
                    WinVerifyTrust(new IntPtr(-1), in action, ref data);
                }
            }
            finally
            {
                Marshal.DestroyStructure<FileInfo>(address);
                Marshal.FreeHGlobal(address);
            }
        }
    }
}
