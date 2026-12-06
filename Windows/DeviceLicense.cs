using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PainelAtalhos
{
    internal sealed class DeviceLicense : IDisposable
    {
        readonly RSACryptoServiceProvider device = NewRsa();
        public string Request { get { return "DMR1." + Convert.ToBase64String(Encoding.UTF8.GetBytes(device.ToXmlString(false))); } }

        public DeviceLicense(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    byte[] key = ProtectedData.Protect(Encoding.UTF8.GetBytes(device.ToXmlString(true)), null, DataProtectionScope.CurrentUser);
                    using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                        target.Write(key, 0, key.Length);
                }
                var saved = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                device.FromXmlString(Encoding.UTF8.GetString(saved));
            }
            catch { device.Dispose(); throw; }
        }

        public License Activate(string code, DateTime now)
        {
            string[] fields = code.Trim().Split('.');
            if (fields.Length != 3 || fields[0] != "DML1" || code.Length > 4096)
                throw new FormatException("Cole uma licença criptografada gerada para esta solicitação.");
            var encrypted = Convert.FromBase64String(fields[1]);
            var signature = Convert.FromBase64String(fields[2]);
            using (var issuer = NewRsa())
            {
                issuer.FromXmlString(PublicKey());
                if (signature.Length != issuer.KeySize / 8 || encrypted.Length != device.KeySize / 8 ||
                    !issuer.VerifyData(encrypted, "SHA256", signature))
                    throw new FormatException("A assinatura da licença é inválida.");
            }
            byte[] payload;
            try { payload = device.Decrypt(encrypted, true); }
            catch (CryptographicException) { throw new FormatException("Esta licença pertence a outro perfil do Windows."); }
            return License.ReadPayload(payload, now);
        }

        public static string Issue(string request, string holder, int days, string issuerPath)
        {
            holder = holder.Trim();
            if (holder.Length == 0 || holder.Length > 80 || holder.IndexOfAny(new[] { '\r', '\n' }) >= 0 || days < 1 || days > 3650)
                throw new FormatException("Informe o nome do titular e uma validade entre 1 e 3650 dias.");
            request = request.Trim();
            if (!request.StartsWith("DMR1.", StringComparison.Ordinal) || request.Length > 4096)
                throw new FormatException("Cole o código de solicitação exibido no DarkMacro do titular.");
            var payload = Encoding.UTF8.GetBytes("DarkMacro-v1\n" +
                DateTime.UtcNow.AddDays(days).Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + holder);
            using (var recipient = NewRsa())
            using (var issuer = NewRsa())
            {
                recipient.FromXmlString(Encoding.UTF8.GetString(Convert.FromBase64String(request.Substring(5))));
                if (!recipient.PublicOnly || recipient.KeySize != 3072)
                    throw new FormatException("O código de solicitação é inválido.");
                issuer.FromXmlString(File.ReadAllText(issuerPath));
                if (issuer.PublicOnly || issuer.ToXmlString(false) != PublicKey())
                    throw new InvalidDataException("A chave de emissão não corresponde a esta versão do DarkMacro.");
                if (payload.Length > recipient.KeySize / 8 - 42)
                    throw new FormatException("O nome é longo demais para esta licença.");
                byte[] encrypted = recipient.Encrypt(payload, true);
                return "DML1." + Convert.ToBase64String(encrypted) + "." +
                    Convert.ToBase64String(issuer.SignData(encrypted, "SHA256"));
            }
        }

        static string PublicKey()
        {
            using (var stream = typeof(DeviceLicense).Assembly.GetManifestResourceStream("LicencaPublica.xml"))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }

        static RSACryptoServiceProvider NewRsa() { return new RSACryptoServiceProvider(3072) { PersistKeyInCsp = false }; }
        public void Dispose() { device.Dispose(); }
    }
}
