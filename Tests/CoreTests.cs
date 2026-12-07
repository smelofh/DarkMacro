using System.Globalization;
using System.Text.Json;
using PainelAtalhos;
using Xunit;

public sealed class CoreTests : IDisposable
{
    static readonly DateTime Day = new(2026, 12, 7);
    readonly string folder = Directory.CreateTempSubdirectory("DarkMacro-tests-").FullName;
    string SettingsPath => Path.Combine(folder, SettingsStore.FileName);

    [Fact]
    public void ExistingAlarmVerification() => AlarmSchedule.Verify();

    [Theory]
    [InlineData("JOÃO DA SILVA", false, "João da Silva")]
    [InlineData("  JOÃO\r\n\tDA SILVA e SOUZA ", false, "João da Silva e Souza")]
    [InlineData("  ANA\n CLARA DOS SANTOS ", true, "Ana")]
    public void ClipboardNames(string input, bool firstOnly, string expected)
    {
        var macro = new Shortcut { Body = "{saudação}/{saudacao}, {nome}! {seu_nome}/{seu-nome}" };
        Assert.Equal($"Bom dia/Bom dia, {expected}! Clara/Clara", macro.Expand(input, 9, "Clara", firstOnly));
    }

    [Theory]
    [InlineData("PainelAtalhos v1", "text\tTeste\t0\tF2\tOi%09João", true)]
    [InlineData("PainelAtalhos v2\t0", "text\tTeste\t0\tF2\tOi%09João", false)]
    public void MigratesLegacyWithBlankLines(string header, string entry, bool active)
    {
        string original = $"\n{header}\r\n\r\n   \r\n{entry}\r\n";
        File.WriteAllText(SettingsPath, original);
        var store = new SettingsStore(folder, folder);
        var result = store.Load(out var notice);
        Assert.Empty(notice);
        Assert.Equal(active, result.Active);
        Assert.Equal("Oi\tJoão", Assert.Single(result.Entries).Body);
        Assert.False(File.Exists(SettingsPath + ".v1-v2.bak"));
        Assert.StartsWith("{", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void RemovesAnExistingMigrationBackupOnlyWhenConfigurationIsValid()
    {
        var store = new SettingsStore(folder, folder);
        string migrationBackup = SettingsPath + ".v1-v2.bak";
        File.WriteAllText(migrationBackup, "PainelAtalhos v2\t0");
        File.WriteAllText(SettingsPath, "{inválido");
        _ = store.Load(out _);
        Assert.True(File.Exists(migrationBackup));
        store.Save(Settings.Defaults());
        _ = store.Load(out var notice);
        Assert.Empty(notice);
        Assert.False(File.Exists(migrationBackup));
        Assert.True(File.Exists(SettingsPath + ".bak"));
    }

    [Fact]
    public void InvalidFileIsBackedUpBeforeReplacingIt()
    {
        const string invalid = "{sem json";
        File.WriteAllText(SettingsPath, invalid);
        var store = new SettingsStore(folder, folder);
        var defaults = store.Load(out var notice);
        Assert.NotEmpty(notice);
        Assert.Equal(invalid, File.ReadAllText(SettingsPath));
        store.Save(defaults);
        Assert.Equal(invalid, File.ReadAllText(SettingsPath + ".bak"));
        Assert.Equal(3, SettingsStore.Read(SettingsPath).Entries.Count);
    }

    [Fact]
    public void ThreeThousandBodiesRoundTripWithoutChanges()
    {
        var macro = new Shortcut { Kind = "text", Name = "Teste", Key = "F3" };
        var destination = Shortcut.Destination("Enviar seleção ao ChatGPT", "F4", 0);
        destination.CustomName = true;
        destination.SendEnter = false;
        var settings = new Settings([macro, destination], false);
        var store = new SettingsStore(folder, folder);
        var random = new Random(411);
        string[] parts = ["%", "%0A", "\t", "\r", "\n", "\r\n\n", "🤝", "👩🏽‍💻", " ação "];
        for (int i = 0; i < 3000; i++)
        {
            macro.Body = "Texto " + i + string.Concat(Enumerable.Range(0, 12).Select(_ => parts[random.Next(parts.Length)]));
            store.Save(settings);
            var result = SettingsStore.Read(SettingsPath);
            Assert.Equal(macro.Body, result.Entries[0].Body);
            Assert.True(result.Entries[1].CustomName);
            Assert.False(result.Entries[1].SendEnter);
        }
    }

    [Fact]
    public void TwoHundredThousandRandomPastesHaveOnlyExpectedOutcomes()
    {
        var random = new Random(20261207);
        string[] noise = ["Previsto", "Realizado", "§", "\n", "\t", "--:--", "😀", "9h32", "99:99", "١٢:٣٠"];
        for (int i = 0; i < 200_000; i++)
        {
            int count = random.Next(1, 20);
            var text = string.Join(" ", Enumerable.Range(0, count).Select(_ => random.Next(4) == 0
                ? noise[random.Next(noise.Length)] : $"{random.Next(28):D2}:{random.Next(67):D2}"));
            AlarmSchedule result;
            try { result = AlarmSchedule.Parse(text, Day.AddMinutes(i % 1440)); }
            catch (FormatException) { continue; }
            Assert.Equal(8, result.Punches.Length);
            Assert.True(result.Punches[^1] - result.Punches[0] < TimeSpan.FromDays(1));
            for (int j = 1; j < 8; j++) Assert.True(result.Punches[j] > result.Punches[j - 1]);
        }
    }

    public static TheoryData<int[]> Shifts => new() {
        new[] { 0, 90, 105, 180, 210, 285, 300, 420 },
        new[] { 0, 120, 135, 240, 300, 360, 375, 505 },
        new[] { 0, 60, 70, 160, 185, 285, 295, 480 }
    };

    [Theory]
    [MemberData(nameof(Shifts))]
    public void AllStartMinutesProduceTwelveEvents(int[] offsets)
    {
        for (int minute = 0; minute < 1440; minute++)
        {
            var start = Day.AddMinutes(minute);
            var raw = string.Join(' ', offsets.Select(offset => start.AddMinutes(offset).ToString("HH:mm", CultureInfo.InvariantCulture)));
            var schedule = AlarmSchedule.Parse(raw, start.AddMinutes(-5));
            Assert.Equal(start, schedule.Punches[0]);
            Assert.Equal(start.AddMinutes(offsets[^1]), schedule.Punches[^1]);
            int events = 0;
            while (schedule.NextEvent() is { } next)
                events += schedule.TakeDue(next.Time).Count();
            Assert.Equal(12, events);
        }
    }

    [Fact]
    public void ReleaseMetadataRequiresAValidatedAsset()
    {
        var installed = new Version(4, 1, 0, 0);
        using var document = JsonDocument.Parse("""
            {"tag_name":"v4.1.1","assets":[
              {"name":12},
              {"name":"DarkMacro.exe","browser_download_url":"https://github.com/smelofh/DarkMacro/releases/download/v4.1.1/DarkMacro.exe",
               "size":120000000,"digest":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]}
            """);
        var release = ReleaseMetadata.ReadRelease(document.RootElement, installed);
        Assert.NotNull(release);
        Assert.Equal(new Version(4, 1, 1, 0), release.Version);
        Assert.Equal(120000000, release.Size);
        using var missing = JsonDocument.Parse("""{"tag_name":"v4.1.1","assets":[]}""");
        Assert.Throws<InvalidDataException>(() => ReleaseMetadata.ReadRelease(missing.RootElement, installed));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
