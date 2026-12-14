using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PainelAtalhos
{
    internal sealed partial class Shortcut
    {
        public string Kind = "", Name = "", Key = "", Body = "", Title = "";
        public int Modifiers, X, Y;
        public bool SendEnter = true, CustomName;
        [JsonIgnore] public bool IsDestination => Kind == "chat";
        [JsonIgnore] public int VirtualKey => ParseKey(Key);
        [JsonIgnore] public int Binding => (Modifiers << 16) | VirtualKey;
        [JsonIgnore]
        public string Caption
        {
            get
            {
                return ((Modifiers & 2) != 0 ? "Ctrl + " : "") + ((Modifiers & 1) != 0 ? "Alt + " : "") +
                    ((Modifiers & 4) != 0 ? "Shift + " : "") + ((Modifiers & 8) != 0 ? "Win + " : "") + Key;
            }
        }

        [GeneratedRegex(@"\r\n\n+")] private static partial Regex ExtraNewlines();
        [GeneratedRegex(@"\r\n|\r|\n")] private static partial Regex AnyNewline();
        [GeneratedRegex(@"(?im)^Aqui é (?:o )?Sergio\b", RegexOptions.CultureInvariant)]
        private static partial Regex GreetingMigration();
        [GeneratedRegex(@"\{(?:nome|saudação|saudacao|atendente|seu[-_]nome)\}", RegexOptions.CultureInvariant)]
        private static partial Regex Placeholder();
        [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Whitespace();
        [GeneratedRegex(@"^F(?:[1-9]|1[0-9]|2[0-4])$", RegexOptions.CultureInvariant)]
        private static partial Regex FunctionKey();

        public Shortcut Copy() { return (Shortcut)MemberwiseClone(); }
        public static string DestinationName(string title) { return title.Length == 0 ? "Enviar seleção" : "Enviar seleção ao " + title; }

        public static string NormalizeBody(string text)
        {
            // Configurações antigas podem ter LFs extras depois de uma quebra do Windows.
            text = ExtraNewlines().Replace(text, "\r\n");
            return AnyNewline().Replace(text, "\r\n");
        }

        [JsonIgnore] public bool UsesName => Body.Contains("{nome}", StringComparison.Ordinal);

        internal static string MigrateGreeting(string text)
        {
            return GreetingMigration().Replace(text, "Aqui é o {seu_nome}");
        }

        public string Expand(string input, int hour, string attendant = "", bool firstNameOnly = false)
        {
            var name = FormatName(input, firstNameOnly);
            var greeting = GreetingForHour(hour);
            string message = Body ?? "";
            if (Kind == "greeting") message = MigrateGreeting(message);
            return Placeholder().Replace(message, m => m.Value switch {
                "{nome}" => name,
                "{atendente}" or "{seu-nome}" or "{seu_nome}" => attendant,
                _ => greeting
            });
        }

        static string FormatName(string input, bool firstNameOnly)
        {
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            var words = Whitespace().Split(input.Trim().ToLower(culture));
            if (firstNameOnly) return culture.TextInfo.ToTitleCase(words[0]);
            for (int index = 0; index < words.Length; index++)
                if (index == 0 || words[index] is not ("da" or "de" or "do" or "das" or "dos" or "e"))
                    words[index] = culture.TextInfo.ToTitleCase(words[index]);
            return string.Join(" ", words);
        }

        internal static string GreetingForHour(int hour)
        {
            if (hour < 5 || hour >= 18) return "Boa noite";
            return hour < 12 ? "Bom dia" : "Boa tarde";
        }

        internal const int FirstFunctionKey = 0x70, LastFunctionKey = 0x87;

        public static int ParseKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            if (FunctionKey().IsMatch(key))
                return FirstFunctionKey + int.Parse(key.AsSpan(1), CultureInfo.InvariantCulture) - 1;
            if (key.Length == 1 && key[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) return key[0];
            return key switch {
                "Backspace" => 0x08, "Tab" => 0x09, "Enter" => 0x0D, "Esc" => 0x1B, "Espaço" => 0x20,
                "PgUp" => 0x21, "PgDn" => 0x22, "End" => 0x23, "Home" => 0x24, "Left" => 0x25,
                "Up" => 0x26, "Right" => 0x27, "Down" => 0x28, "Insert" => 0x2D, "Delete" => 0x2E, _ => 0
            };
        }

        public static Shortcut Destination(string name, string key, int modifiers)
        {
            return new Shortcut { Kind = "chat", Name = name, Key = key, Modifiers = modifiers,
                Title = "ChatGPT" };
        }
    }

    internal sealed class Settings
    {
        public readonly List<Shortcut> Entries;
        public readonly bool Active;
        public readonly string Attendant;
        public Settings(List<Shortcut> entries, bool active, string attendant = "")
        { Entries = entries; Active = active; Attendant = attendant; }

        public static Settings Defaults()
        {
            return new Settings(new List<Shortcut> {
                new Shortcut { Kind = "greeting", Name = "Saudação", Key = "F2",
                    Body = "{saudacao}, {nome}! Tudo bem?\r\nAqui é o {seu_nome}, vou te ajudar por aqui.\r\nPode deixar que já estou vendo isso com você, só um instante." },
                new Shortcut { Kind = "farewell", Name = "Despedida", Key = "F3",
                    Body = "Foi um prazer te ajudar hoje! Desejo ótimas rotas e muita proteção no seu dia.\r\n\r\nSe o meu atendimento resolveu sua dúvida, sua avaliação no app faz toda a diferença para o meu trabalho." },
                Shortcut.Destination("Enviar seleção ao ChatGPT", "F4", 0)
            }, true);
        }

        public void Validate()
        {
            var used = new Dictionary<int, string>();
            foreach (var entry in Entries)
            {
                if (String.IsNullOrWhiteSpace(entry.Name)) throw new InvalidDataException("Preencha o nome.");
                if (entry.VirtualKey == 0 || entry.Modifiers < 0 || entry.Modifiers > 15 ||
                    (entry.VirtualKey < Shortcut.FirstFunctionKey || entry.VirtualKey > Shortcut.LastFunctionKey) && (entry.Modifiers & 11) == 0)
                    throw new InvalidDataException("Escolha uma tecla válida.");
                if (entry.IsDestination) ValidateDestination(entry);
                else if (String.IsNullOrWhiteSpace(entry.Body)) throw new InvalidDataException("Preencha o texto da mensagem.");
                if (entry.Kind != "text" && entry.Kind != "chat" && entry.Kind != "greeting" && entry.Kind != "farewell")
                    throw new InvalidDataException("Tipo de macro desconhecido.");
                if (used.TryGetValue(entry.Binding, out var owner))
                    throw new InvalidDataException(entry.Caption + " já está atribuído a “" + owner + "”.");
                used.Add(entry.Binding, entry.Name);
            }
        }

        public static void ValidateDestination(Shortcut entry)
        {
            if (String.IsNullOrWhiteSpace(entry.Title)) throw new InvalidDataException("Informe o título da janela de destino.");
            if (entry.X < -99999 || entry.X > 99999 || entry.Y < -99999 || entry.Y > 99999)
                throw new InvalidDataException("O deslocamento está fora dos limites.");
        }
    }

    internal sealed class SettingsStore
    {
        internal const string FileExtension = ".dmacro";
        internal const string FileName = "darksave" + FileExtension;
        const string MigrationBackupSuffix = ".v1-v2.bak";
        readonly string portable, local, legacyPortable, legacyLocal;
        readonly string writePath;
        readonly object saveLock = new();
        List<SavedNote> notes = new();
        Settings? savedSettings;
        string? unprotectedFile;
        public SettingsStore(string folder, string localFolder)
        {
            portable = Path.Combine(folder, FileName);
            local = Path.Combine(localFolder, "DarkMacro", FileName);
            legacyPortable = Path.Combine(folder, "PainelAtalhos.tsv");
            legacyLocal = Path.Combine(localFolder, "PainelAtalhos", "atalhos.tsv");
            writePath = portable;
            var probe = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                if (File.Exists(portable) && (File.GetAttributes(portable) & FileAttributes.ReadOnly) != 0)
                    writePath = local;
                else using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose)) { }
            }
            catch (IOException) { writePath = local; }
            catch (UnauthorizedAccessException) { writePath = local; }
        }

        public Settings Load(out string notice)
        {
            notice = "";
            var otherPath = writePath == portable ? local : portable;
            var source = new[] { writePath, otherPath, legacyPortable, legacyLocal }.FirstOrDefault(File.Exists);
            if (source == null) return savedSettings = Settings.Defaults();
            Settings result;
            bool legacy;
            try { result = Read(source, out legacy, out notes);
                savedSettings = result; }
            catch (Exception error)
            {
                notice = "Configuração inválida. Exibindo os padrões. " + error.Message;
                try { Backup(source); }
                catch (Exception backupError) when (backupError is IOException or UnauthorizedAccessException)
                {
                    unprotectedFile = source;
                    notice += " O backup falhou e o arquivo original foi protegido.";
                }
                return savedSettings = Settings.Defaults();
            }
            if (!legacy) RemoveMigrationBackup(source + MigrationBackupSuffix);
            if (legacy || source != writePath)
            {
                string? migrationBackup = null;
                if (legacy)
                {
                    try { migrationBackup = Backup(source, MigrationBackupSuffix); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        unprotectedFile = source;
                        notice = "Configuração carregada sem migrar porque o backup falhou. " + error.Message;
                        return result;
                    }
                }
                try
                {
                    Save(result);
                    if (migrationBackup != null)
                    {
                        _ = Read(writePath);
                        RemoveMigrationBackup(migrationBackup);
                        if (source == writePath) RemoveMigrationBackup(source + MigrationBackupSuffix);
                    }
                }
                catch (Exception error) { notice = "Configuração carregada. Não foi possível criar " + FileName + ". " + error.Message; }
            }
            return result;
        }

        public static Settings Read(string path) => Read(path, out _, out _);

        static Settings Read(string path, out bool legacy, out List<SavedNote> notes)
        {
            notes = new();
            var contents = File.ReadAllText(path, Encoding.UTF8);
            legacy = !contents.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal);
            if (legacy) return ReadLegacy(contents);
            var document = JsonSerializer.Deserialize(contents, SettingsJson.Default.SettingsDocument);
            if (document?.Version != 3 || document.Entries == null || document.Attendant == null)
                throw new InvalidDataException("Versão da configuração JSON inválida ou desconhecida.");
            foreach (var item in document.Entries)
            {
                if (item == null || item.Kind == null || item.Key == null || item.Name == null || item.Body == null || item.Title == null)
                    throw new InvalidDataException("A configuração contém uma macro incompleta.");
                if (item.IsDestination && !item.CustomName) item.Name = Shortcut.DestinationName(item.Title);
            }
            notes = document.Notes?.Where(note => note != null && note.Text != null && Guid.TryParseExact(note.Id, "N", out _))
                .DistinctBy(note => note.Id, StringComparer.OrdinalIgnoreCase).ToList() ?? new();
            var settings = new Settings(document.Entries, document.Active, document.Attendant);
            settings.Validate();
            return settings;
        }

        static Settings ReadLegacy(string contents)
        {
            var lines = contents.Split('\n').Select(line => line.TrimEnd('\r'))
                .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            if (lines.Length == 0) throw new InvalidDataException("Arquivo de configurações vazio.");
            bool legacy = lines[0] == "PainelAtalhos v1";
            if (!legacy && lines[0] != "PainelAtalhos v2\t0" && lines[0] != "PainelAtalhos v2\t1")
                throw new InvalidDataException("Formato de configurações desconhecido.");
            var entries = new List<Shortcut>();
            string attendant = "";
            foreach (var line in lines.Skip(1))
            {
                var parts = line.Split('\t');
                if (!legacy && parts.Length == 2 && parts[0] == "licenca") continue;
                if (!legacy && parts.Length == 2 && parts[0] == "atendente")
                {
                    attendant = Decode(parts[1]);
                    continue;
                }
                bool destination = parts[0] == "chat";
                int modifiers;
                if (parts.Length != (destination && !legacy ? 8 : 5) ||
                    !Int32.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out modifiers))
                    throw new InvalidDataException("Registro de macro inválido.");
                if (destination)
                {
                    var item = Shortcut.Destination(Decode(parts[1]), parts[3], modifiers);
                    if (!legacy)
                    {
                        item.Title = Decode(parts[4]);
                        item.SendEnter = parts[5] != "0";
                        item.CustomName = parts[5] == "1" ||
                            (parts[5] == "0" && item.Name != Shortcut.DestinationName(item.Title));
                        item.X = Int32.Parse(parts[6], CultureInfo.InvariantCulture);
                        item.Y = Int32.Parse(parts[7], CultureInfo.InvariantCulture);
                    }
                    if (!item.CustomName) item.Name = Shortcut.DestinationName(item.Title);
                    entries.Add(item);
                }
                else
                {
                    string body = Shortcut.NormalizeBody(Decode(parts[4]));
                    entries.Add(new Shortcut { Kind = parts[0], Name = Decode(parts[1]), Modifiers = modifiers,
                        Key = parts[3], Body = parts[0] == "greeting" ? Shortcut.MigrateGreeting(body) : body });
                }
            }
            var result = new Settings(entries, legacy || lines[0].EndsWith("\t1", StringComparison.Ordinal), attendant);
            result.Validate();
            return result;
        }

        public void Save(Settings settings)
        {
            lock (saveLock)
            {
                Write(settings, notes);
                savedSettings = settings;
            }
        }

        internal void SaveNote(SavedNote note)
        {
            lock (saveLock)
            {
                var next = notes.Where(item => !string.Equals(item.Id, note.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                next.Add(note);
                Write(savedSettings ?? Settings.Defaults(), next);
                notes = next;
            }
        }

        internal void DeleteNote(string id)
        {
            lock (saveLock)
            {
                var next = notes.Where(note => !string.Equals(note.Id, id, StringComparison.OrdinalIgnoreCase)).ToList();
                Write(savedSettings ?? Settings.Defaults(), next);
                notes = next;
            }
        }

        /// <summary>Persiste a ordem manual das notas: cada id recebe seu
        /// índice na lista exibida. Notas sem Order (&lt;0) continuam sendo
        /// ordenadas por data, como antes.</summary>
        internal void ReorderNotes(IReadOnlyList<string> orderedIds)
        {
            lock (saveLock)
            {
                var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < orderedIds.Count; i++) positions[orderedIds[i]] = i;
                var next = notes.Select(note => positions.TryGetValue(note.Id, out int order)
                    ? note with { Order = order } : note).ToList();
                Write(savedSettings ?? Settings.Defaults(), next);
                notes = next;
            }
        }

        internal SavedNote[] LoadNotes()
        {
            lock (saveLock)
            {
                var folder = Path.Combine(Path.GetDirectoryName(writePath)!, "Notas");
                if (!Directory.Exists(folder)) return notes.ToArray();
                var legacy = new List<(string TextPath, string SizePath)>();
                var next = notes.ToList();
                foreach (var file in new DirectoryInfo(folder).GetFiles("*.txt"))
                {
                    var id = Path.GetFileNameWithoutExtension(file.Name);
                    if (!Guid.TryParseExact(id, "N", out _)) continue;
                    string text = File.ReadAllText(file.FullName);
                    var sizeFile = Path.ChangeExtension(file.FullName, ".size");
                    var size = File.Exists(sizeFile) ? File.ReadAllText(sizeFile).Split(' ') : [];
                    int width = 0, height = 0;
                    if (size.Length == 2) { int.TryParse(size[0], out width); int.TryParse(size[1], out height); }
                    var existing = next.Find(note => string.Equals(note.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (existing == null) next.Add(new SavedNote(id, text, file.LastWriteTime, width, height));
                    if (existing == null || existing.Text == text) legacy.Add((file.FullName, sizeFile));
                }
                if (next.Count != notes.Count)
                {
                    Write(savedSettings ?? Settings.Defaults(), next);
                    notes = next;
                }
                foreach (var files in legacy)
                {
                    RemoveMigrationBackup(files.TextPath);
                    if (!File.Exists(files.TextPath)) RemoveMigrationBackup(files.SizePath);
                }
                try { Directory.Delete(folder); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return notes.ToArray();
            }
        }

        void Write(Settings settings, List<SavedNote> notes)
        {
            if (unprotectedFile == writePath)
                throw new IOException("Faça backup do arquivo de configuração original antes de salvá-lo.");
            settings.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(writePath)!);
            var temp = writePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var document = new SettingsDocument(3, settings.Active, settings.Attendant, settings.Entries, notes);
                    JsonSerializer.Serialize(stream, document, SettingsJson.Default.SettingsDocument);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temp, writePath, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        static void RemoveMigrationBackup(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string Backup(string path, string suffix = ".bak")
        {
            string destination = path + suffix;
            if (File.Exists(destination))
            {
                if (File.ReadAllBytes(destination).SequenceEqual(File.ReadAllBytes(path))) return destination;
                destination += "." + Guid.NewGuid().ToString("N");
            }
            File.Copy(path, destination);
            return destination;
        }

        static string Decode(string value) { return value.Replace("%0A", "\n").Replace("%0D", "\r").Replace("%09", "\t").Replace("%25", "%"); }
    }

    internal sealed record SavedNote(string Id, string Text, DateTime Updated, int Width = 0, int Height = 0, string? Title = null, int Order = -1);

    internal sealed record SettingsDocument(int Version, bool Active, string Attendant, List<Shortcut> Entries, List<SavedNote>? Notes = null);

    [JsonSourceGenerationOptions(IncludeFields = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
    [JsonSerializable(typeof(SettingsDocument))]
    internal partial class SettingsJson : JsonSerializerContext { }
}
