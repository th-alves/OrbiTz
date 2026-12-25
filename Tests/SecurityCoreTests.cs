using System.IO;
using System.IO.Pipes;

namespace TzOrbity.Tests;

static partial class Program
{
    static void SecurityCoreTests()
    {
        Console.WriteLine("segurança: linha de comando, pipe, rotinas e volta de versão");
        Check("texto de aviso não vale como opção", Cli.Switches(new[] { "--notify", "--connect-codex", "--disconnect-claude" }) is ["--notify"]);
        Check("mensagem de agente não vale como opção", Cli.Switches(new[] { "--agent", "claude", "--message", "--safe-mode", "--state", "done" })
            .SequenceEqual(new[] { "--agent", "claude", "--message", "--state", "done" }));
        Check("opção de verdade continua valendo", Cli.Switches(new[] { "--connect-claude" }) is ["--connect-claude"]
            && Cli.Switches(new[] { "--safe-mode", "--notify", "a" }).Contains("--safe-mode"));

        string name = "tzorbity-teste-" + Guid.NewGuid().ToString("N");
        using (var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
        using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Identification))
        {
            var wait = server.WaitForConnectionAsync();
            client.Connect(2000);
            wait.Wait(2000);
            Check("o pipe deste usuário é reconhecido só com permissão de escrita", Ipc.Ours(client));
        }

        string before = Settings.Current.Routines;
        try
        {
            Settings.Current.Routines = "A = routine B\nB = routine A";
            Hub.RunRoutine("A");
            Check("rotina que chama a si mesma não derruba o app", true);
        }
        finally { Settings.Current.Routines = before; }

        var files = new[] { @"C:\p\TzIsland-4.12.1-full.nupkg", @"C:\p\TzIsland-4.12.0-full.nupkg", @"C:\p\TzIsland-4.13.0-delta.nupkg", @"C:\p\releases.win.json" };
        Check("a volta de versão tira os outros pacotes, inclusive o da versão atual",
            UpdatePlan.Leftovers(files, "TzIsland-4.12.0-full.nupkg").SequenceEqual(new[] { files[0], files[2] }));
        var asset = new UpdatePlan.Asset("x", "AA", "BB", 1);
        Check("SHA1 certo não salva um SHA256 errado", !UpdatePlan.Matches(asset, "ZZ", "BB") && UpdatePlan.Matches(asset, "aa", null));
        Check("SHA1 só vale em feed sem SHA256", UpdatePlan.Matches(asset with { Sha256 = null }, "ZZ", "bb"));
        var held = BackupReview.Lines(new AppSettings { UpdateHoldVersion = "99.0.0" }, new AppSettings());
        var kept = new AppSettings { UpdateHoldVersion = "99.0.0", UpdateCheckEnabled = false };
        BackupReview.Keep(kept, new AppSettings());
        Check("um backup não pausa as atualizações sem perguntar", held is ["Atualizações: pausadas"] && kept is { UpdateHoldVersion: "", UpdateCheckEnabled: true });
        var many = Enumerable.Range(0, 20).Select(i => $"Atalho \"a{i}\": x").Append("Calendário: mau.example").ToList();
        string shown = BackupReview.Short(many, 12);
        Check("muitos atalhos não escondem os outros tipos de item", shown.Contains("Calendário: mau.example")
            && shown.EndsWith("e mais 9, que não cabem aqui: Atalho (9)"), shown);
        Check("texto de agente igual a uma opção continua sendo texto",
            Cli.Parse(new[] { "--agent", "x", "--message", "--notify" }) is { Type: "agent", Text: "--notify" }
            && Cli.Parse(new[] { "--agent", "x", "--message", "--routine", "--state", "done" }) is { Type: "agent", Text: "--routine", State: "done" });
        Check("o Explorador é aberto pelo caminho inteiro", Path.IsPathFullyQualified(Native.Explorer) && File.Exists(Native.Explorer));
    }
}
