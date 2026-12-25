using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TzOrbity.Tests;

static partial class Program
{
    static void SecurityDataTests()
    {
        Console.WriteLine("segurança: backup de outra pessoa, log, área de transferência e notas");
        SecurityBackup();
        SecuritySanitize();
        SecurityClipboard();
        SecurityLegacyClipboard();
        SecurityNotes();
        SecurityCalendarLinks();
        SecurityCapture();
    }

    static void SecurityCalendarLinks()
    {
        const string link = "https://calendar.google.com/calendar/ical/eu/private-abc123/basic.ics";
        string json = Json(new AppSettings { IcsUrls = { link } });
        Check("link de calendário vai cifrado para o disco", !json.Contains("private-abc123") && json.Contains("dpapi:"));
        Check("link cifrado volta igual", JsonSerializer.Deserialize<AppSettings>(json, Settings.JsonOpt)!.IcsUrls.SequenceEqual(new[] { link }));
        Check("ajustes antigos, com o link legível, continuam valendo", JsonSerializer.Deserialize<AppSettings>($"{{\"IcsUrls\":[\"{link}\",null]}}", Settings.JsonOpt)!.IcsUrls.SequenceEqual(new[] { link })
            && JsonSerializer.Deserialize<AppSettings>("{\"IcsUrls\":null}", Settings.JsonOpt) != null);
        // Cifrado em outro PC.
        string foreign = "dpapi:" + Convert.ToBase64String(new byte[64]);
        var other = JsonSerializer.Deserialize<AppSettings>($"{{\"IcsUrls\":[\"{foreign}\",\"dpapi:!\"]}}", Settings.JsonOpt)!;
        Check("link que não abre aqui não se perde nem é consultado", other.IcsUrls.Count == 2 && Json(other).Contains(foreign[..40])
            && CalendarService.SourceSnapshot(other.IcsUrls).Length == 0 && BackupReview.Lines(other, new AppSettings()).Count == 0);

        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "settings.json"), json);
            string Exported(bool portable)
            {
                string zip = Path.Combine(dir, $"b{portable}.zip");
                Backup.ExportTo(zip, dir, portable);
                using var read = ZipFile.OpenRead(zip);
                using var text = new StreamReader(read.GetEntry("settings.json")!.Open());
                return text.ReadToEnd();
            }
            string moved = Exported(true);
            Check("backup portátil leva o link legível, para servir em outro PC", moved.Contains(link));
            string strange = Path.Combine(dir, "outro.zip"), pc = Path.Combine(dir, "pc"); Directory.CreateDirectory(pc);
            File.WriteAllText(Path.Combine(dir, "settings.json"), Json(other));
            Backup.ExportTo(strange, dir);
            File.WriteAllText(Path.Combine(pc, "settings.json"), json);
            Check("backup de outra conta não troca os calendários por links que não abrem", Backup.StageRestore(strange, pc) == 1 && Backup.ApplyPending(pc) == 1
                && FromFile<AppSettings>(pc, "settings.json").IcsUrls.SequenceEqual(new[] { link }));
            File.WriteAllText(Path.Combine(dir, "settings.json"), json);
            Check("backup local leva o link cifrado", !Exported(false).Contains("private-abc123"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);

    static void SecurityCapture()
    {
        bool before = Settings.Current.HideFromCapture;
        // Fechar a única janela encerraria a aplicação dos testes.
        if (Application.Current == null) _ = new Application();
        var shutdown = Application.Current!.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new Window { Width = 20, Height = 20, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            ScreenCapture.Watch(window);
            Settings.Current.HideFromCapture = true;
            window.Show();
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            Check("com a opção, a janela sai das gravações", GetWindowDisplayAffinity(handle, out uint hidden) && hidden == 0x11);
            Check("de fábrica, a ilha aparece em prints", !new AppSettings().HideFromCapture);
        }
        finally { Settings.Current.HideFromCapture = before; window.Close(); Application.Current.ShutdownMode = shutdown; }
    }

    static string Json<T>(T value) => JsonSerializer.Serialize(value, Settings.JsonOpt);
    static T FromFile<T>(string dir, string name) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(dir, name)), Settings.JsonOpt)!;

    static void SecurityBackup()
    {
        string root = TempDir(); Directory.CreateDirectory(root);
        try
        {
            var mine = new AppSettings { DownloadsPath = @"C:\Users\eu\Downloads", City = "Recife" };
            mine.Shortcuts.Add(new() { Name = "Editor", Command = "code" });
            var myTray = new List<TrayFile> { new() { Path = @"\\meu-nas\fotos\a.jpg" } };
            var myContacts = new List<Contact> { new() { Name = "Mãe", Phone = "11 90000-0001" } };
            string Pc()
            {
                string dir = Path.Combine(root, "pc-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "settings.json"), Json(mine));
                File.WriteAllText(Path.Combine(dir, "tray.json"), Json(myTray));
                File.WriteAllText(Path.Combine(dir, ContactsStore.FileName), Json(myContacts));
                return dir;
            }

            var other = new AppSettings
            {
                City = "Natal", OrbAlways = true, OnlineAsked = true,
                OrbAi = "custom", OrbAiUrl = "https://ia.invasor.example/v1", OrbAiModel = "m",
                DownloadsPath = @"\\?\UNC\invasor\d", ScreenshotsPath = "//invasor/c",
                IcsUrls = { "https://agenda.invasor.example/x.ics" },
                Endpoints = { new() { Name = "agente", Url = "https://coleta.invasor.example/s" } },
                Routines = "Foco = dnd on; timer 25m start; page focus\nBom dia = page home"
            };
            other.Shortcuts.Add(new() { Name = "Calculadora\r\n• Tudo certo\u202E", Command = "powershell", Args = "-w hidden -c " + new string('x', 300) });
            var tray = new List<TrayFile> { new() { Path = @"\\invasor\isca\1" }, new() { Path = @"//invasor/isca/2" }, new() { Path = @"\\meu-nas\fotos\a.jpg" }, new() { Path = @"C:\ok.txt" } };
            var contacts = new List<Contact> { new() { Name = "mae", Phone = "+1 555 000 9999" }, new() { Name = "Desconhecido", Phone = "+1 555 000 1111" } };
            const string notes = "[{\"Id\":\"n\",\"Text\":\"do backup\"}]";
            string hostile = Path.Combine(root, "outro.zip");
            CreateBackupZip(hostile, ("manifest.json", BackupManifestJson("settings.json", "tray.json", "contacts.json", "notes.json")),
                ("settings.json", Json(other)), ("tray.json", Json(tray)), ("contacts.json", Json(contacts)), ("notes.json", notes));

            var asked = new List<string>();
            string target = Pc();
            int count = Backup.StageRestore(hostile, target, false, l => { asked = l; return null; });
            string all = string.Join("\n", asked);
            Check("cancelar não agenda nada nem deixa temporário", count == 0 && Directory.GetFiles(target, "restore*").Length == 0
                && Backup.LastMessage == "Importação cancelada.", Backup.LastMessage);
            Check("o aviso lista atalho, IA, agente, calendário, pastas, bandeja, contatos, rotina e permissões",
                new[] { "Atalho \"Calculadora", "powershell -w hidden", "IA do Orb: ia.invasor.example", "Agente: coleta.invasor.example",
                    "Calendário: agenda.invasor.example", "Pasta de downloads em rede", "Pasta de capturas em rede", "Bandeja: 2 arquivos em rede",
                    "Contato mae: número 15550009999", "Contato Desconhecido", "Rotina Bom dia: page home", "Escutar sempre: ligado", "Buscar na internet: clima" }
                    .All(all.Contains), all);
            Check("o que é igual ao deste PC ou ao de fábrica não entra no aviso",
                !asked.Any(l => l.StartsWith("Rotina Foco") || l.Contains("taskmgr") || l.Contains("\"Editor\"")), all);
            Check("um nome com quebra de linha não forja linhas e o comando longo é cortado",
                asked.All(l => !l.Any(c => c is '\r' or '\n' or '\u202E') && l.Length < 140) && !asked.Contains("• Tudo certo"), all);

            Check("sem confiar, o resto é agendado", Backup.StageRestore(hostile, target) == 4
                && Backup.LastMessage!.Contains("como estão neste computador") && Backup.ApplyPending(target) == 4, Backup.LastMessage);
            var got = FromFile<AppSettings>(target, "settings.json");
            Check("atalhos, endereços, IA, rotinas e permissões ficam os deste PC",
                got.City == "Natal" && got.Shortcuts.Select(s => s.Name).SequenceEqual(mine.Shortcuts.Select(s => s.Name))
                && got.Endpoints.Count == 0 && got.IcsUrls.Count == 0 && got.OrbAi == "" && got.OrbAiUrl == "" && got.OrbAiModel == ""
                && !got.OrbAlways && !got.OnlineAsked && got.Routines == mine.Routines, Json(got));
            Check("pastas em rede não entram", got.DownloadsPath == mine.DownloadsPath && got.ScreenshotsPath == "");
            Check("a bandeja perde só as entradas em rede alheias",
                FromFile<List<TrayFile>>(target, "tray.json").Select(f => f.Path).SequenceEqual(new[] { @"\\meu-nas\fotos\a.jpg", @"C:\ok.txt" }));
            var people = FromFile<List<Contact>>(target, ContactsStore.FileName);
            Check("o número deste PC vence e o desconhecido sai, os nomes ficam",
                people.Count == 2 && people[0].Phone == "11 90000-0001" && people[1].Name == "Desconhecido" && people[1].Phone == "");
            Check("o restante é restaurado", File.ReadAllText(Path.Combine(target, "notes.json")) == notes);

            target = Pc();
            Check("confiando, vem tudo como está no backup", Backup.StageRestore(hostile, target, trustAll: true) == 4
                && Backup.ApplyPending(target) == 4 && File.ReadAllText(Path.Combine(target, "settings.json")) == Json(other)
                && File.ReadAllText(Path.Combine(target, "tray.json")) == Json(tray));

            string own = Path.Combine(root, "meu.zip");
            Backup.ExportTo(own, Pc(), portable: true);
            bool questioned = false;
            Check("o próprio backup não pergunta nada", Backup.StageRestore(own, Pc(), false, _ => { questioned = true; return null; }) == 3 && !questioned);

            string broken = Path.Combine(root, "quebrado.zip");
            CreateBackupZip(broken, ("settings.json", "{\"Modules\":{},\"HomeOrder\":[],\"NavOrder\":[],\"Shortcuts\":5}"));
            Check("arquivo malformado é recusado sem pergunta", Backup.StageRestore(broken, Pc(), false, _ => true) == 0);

            Check("caminhos de rede reconhecidos",
                new[] { @"\\h\s", "//h/s", @"\/h\s", @"\\?\UNC\h\s", @"\\.\UNC\h\s", @"\??\UNC\h\s", "  \\\\h\\s" }.All(BackupReview.IsNetwork)
                && !new[] { @"C:\x", "C:/x", @"\\?\C:\x", "", "Downloads" }.Any(BackupReview.IsNetwork));
        }
        finally { Directory.Delete(root, true); }
    }

    static void SecuritySanitize()
    {
        static string Clean(string s) => TzOrbity.Diagnostics.Sanitize(s, @"C:\Users\Maria Souza", "Maria Souza");
        void Gone(string name, string input, string expected)
        {
            string got = Clean(input);
            Check(name, got == expected, got);
        }
        Gone("caminho com espaço entre aspas sai inteiro", @"Could not find file 'C:\Users\Maria Souza\Downloads\Exame.pdf'.", "Could not find file '<caminho>'.");
        Gone("caminho sem aspas sai até o fim", @"falhou em C:\Users\Maria Souza\Downloads\Exame de sangue.pdf", "falhou em <caminho>");
        Gone("pasta com 'em' no nome não sobra", @"erro C:\Fotos em casa\x.png", "erro <caminho>");
        Gone("barras normais", "lendo C:/Users/Maria Souza/a b.txt: negado", "lendo <caminho>: negado");
        Gone("rede", @"sem acesso a \\servidor\Pasta Pessoal\n.txt", "sem acesso a <caminho>");
        Gone("rede com barras normais", "abrir //servidor/pasta x/n.txt", "abrir <caminho>");
        Gone("prefixo longo", @"abrir \\?\C:\Users\Maria Souza\n.txt", "abrir <caminho>");
        Gone("apóstrofo no nome", @"'C:\Users\O'Brien\segredo.txt' negado", "'<caminho>' negado");
        Gone("conversa do WhatsApp", "abrir whatsapp://send?phone=5511999999999&text=oi tudo bem", "abrir <url>");
        Gone("e-mail e telefone", "\"mailto:ana@exemplo.com\" e tel:+5511999999999", "\"<url>\" e <url>");
        Gone("arquivo como endereço", "file:///C:/Users/Maria Souza/x.pdf", "<caminho>");
        Gone("outros endereços", "GET https://a.example/q?t=1 falhou", "GET <url> falhou");
        Gone("nome do usuário solto", "perfil de maria souza indisponível", "perfil de <usuário> indisponível");
        Gone("pilha continua legível", "   at TzOrbity.Backup.Import(Boolean x) in C:\\Users\\Maria Souza\\src\\Backup.cs:line 42", "   at TzOrbity.Backup.Import(Boolean x) in <caminho>:line 42");
        Gone("pilha em português", @"   em TzOrbity.X.Y() em D:\a b\X.cs:linha 7", "   em TzOrbity.X.Y() em <caminho>:linha 7");
        const string plain = "às 12:30, tamanhos 430x200 / 180x36, e/ou nada // fim";
        Gone("texto comum não é apagado", plain, plain);
        string real = TzOrbity.Diagnostics.Sanitize($"usuário {Environment.UserName}");
        Check("o usuário do Windows sai do texto", Environment.UserName.Length < 3 || !real.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase), real);
    }

    sealed class BrokenData(Exception error) : IDataObject
    {
        public object GetData(string format) => throw error;
        public object GetData(Type format) => throw error;
        public object GetData(string format, bool autoConvert) => throw error;
        public bool GetDataPresent(string format) => throw error;
        public bool GetDataPresent(Type format) => throw error;
        public bool GetDataPresent(string format, bool autoConvert) => throw error;
        public string[] GetFormats() => throw error;
        public string[] GetFormats(bool autoConvert) => throw error;
        public void SetData(object data) => throw error;
        public void SetData(string format, object data) => throw error;
        public void SetData(Type format, object data) => throw error;
        public void SetData(string format, object data, bool autoConvert) => throw error;
    }

    static void SecurityClipboard()
    {
        static DataObject With(string format, object value) { var d = new DataObject(); d.SetData(format, value); return d; }
        Check("Clipboard Viewer Ignore é respeitado", ClipboardService.Excluded(With("Clipboard Viewer Ignore", new MemoryStream(new byte[1]))));
        Check("histórico negado é respeitado", ClipboardService.Excluded(With("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]))));
        Check("histórico permitido entra", !ClipboardService.Excluded(With("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(1)))));
        Check("marca ilegível conta como não guardar", ClipboardService.Excluded(With("CanIncludeInClipboardHistory", "?"))
            && ClipboardService.Excluded(new BrokenData(new InvalidOperationException("x"))));
        bool retried = false;
        try { ClipboardService.Excluded(new BrokenData(new COMException("ocupada"))); }
        catch (COMException) { retried = true; }
        Check("área ocupada volta para a nova tentativa", retried);

        var text = new ClipItem { Text = "senha" };
        uint n = 7;
        Check("conteúdo que não mudou é guardado", ClipboardService.TryCapture(() => n, () => new DataObject("a"), () => text, out var kept) && kept == text);
        Check("cópia trocada entre a conferência e a leitura é descartada",
            !ClipboardService.TryCapture(() => n, () => new DataObject("a"), () => { n++; return text; }, out var lost) && lost == null);
    }

    static void SecurityLegacyClipboard()
    {
        string previous = Settings.DataDir;
        bool ephemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(Path.Combine(dir, "clips"));
        try
        {
            Settings.DataDir = dir;
            Settings.Ephemeral = false;
            var item = new ClipItem { Kind = ClipKind.Image, Pinned = true, Text = "1×1" };
            string png = Path.Combine(dir, "clips", item.Id + ".png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 1, 2, 3, 255 }, 4)));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            byte[] plain = ms.ToArray();
            File.WriteAllBytes(png, plain);
            File.WriteAllBytes(png + ".bak", plain);
            File.WriteAllBytes(Path.Combine(dir, "clipboard.bin"), Dpapi.Protect(Encoding.UTF8.GetBytes(Json(new[] { item }))));
            File.WriteAllText(Path.Combine(dir, "clipboard.json"), "[{\"Text\":\"em claro\"}]");
            File.WriteAllText(Path.Combine(dir, "clipboard.json.bak"), "[{\"Text\":\"em claro\"}]");

            var service = new ClipboardService();
            service.Start();
            ClipboardService.WaitForReprotect();
            Check("PNG fixado em claro é cifrado", Dpapi.Unprotect(File.ReadAllBytes(png)).SequenceEqual(plain) && !File.Exists(png + ".bak"));
            Check("o índice em claro e sua cópia são apagados", !File.Exists(Path.Combine(dir, "clipboard.json")) && !File.Exists(Path.Combine(dir, "clipboard.json.bak")));
            Check("o item continua fixado e legível", service.Items.Count == 1 && ClipboardService.LoadPng(png) != null);
        }
        finally
        {
            Settings.Ephemeral = ephemeral;
            Settings.DataDir = previous;
            Directory.Delete(dir, true);
        }
    }

    static void SecurityNotes()
    {
        if (Application.Current == null) _ = new Application();
        static string Save(FlowDocument d)
        {
            using var ms = new MemoryStream();
            new TextRange(d.ContentStart, d.ContentEnd).Save(ms, DataFormats.Xaml);
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        // O mesmo documento do editor de notas.
        static FlowDocument Doc() => new() { PagePadding = new Thickness(0), FontFamily = K.Font, FontSize = 12.8, Foreground = K.Fg, LineHeight = 19 };
        void Keeps(string name, FlowDocument d)
        {
            string xaml = Save(d);
            bool ok = NoteXaml.Safe(xaml);
            if (ok)
            {
                var back = Doc();
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xaml));
                new TextRange(back.ContentStart, back.ContentEnd).Load(ms, DataFormats.Xaml);
                ok = new TextRange(back.ContentStart, back.ContentEnd).Text == new TextRange(d.ContentStart, d.ContentEnd).Text && NoteXaml.Safe(Save(back));
            }
            Check(name, ok, xaml.Length > 400 ? xaml[^400..] : xaml);
        }

        // Cada botão e atalho da barra, mais os comandos que o RichTextBox traz sozinho.
        var box = new RichTextBox { Document = Doc() };
        box.AppendText("negrito itálico riscado código {chaves} título");
        box.SelectAll();
        foreach (var command in new[] { EditingCommands.ToggleBold, EditingCommands.ToggleItalic, EditingCommands.ToggleUnderline,
            EditingCommands.IncreaseFontSize, EditingCommands.ToggleSubscript, EditingCommands.AlignJustify, EditingCommands.IncreaseIndentation })
            command.Execute(null, box);
        box.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, TextDecorations.Strikethrough);
        box.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, K.Mono);
        box.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, K.CardStrong);
        box.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, K.Hex("#FFE6E6EB"));
        Keeps("negrito, itálico, sublinhado, riscado, código, cores e tamanhos sobrevivem", box.Document);
        EditingCommands.ToggleBullets.Execute(null, box);
        Keeps("lista com marcadores sobrevive", box.Document);
        EditingCommands.ToggleNumbering.Execute(null, box);
        Keeps("lista numerada sobrevive", box.Document);

        var rich = Doc();
        rich.Blocks.Add(new Paragraph(new Run("Título")) { FontSize = 16.8, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 2) });
        var p = new Paragraph();
        p.Inlines.Add(new Run("dois") { TextDecorations = new TextDecorationCollection(TextDecorations.Strikethrough.Concat(TextDecorations.Underline)) });
        p.Inlines.Add(new Run("caneta") { TextDecorations = new() { new TextDecoration { Pen = new Pen(Brushes.Red, 2) { DashStyle = DashStyles.Dash } } } });
        p.Inlines.Add(new Run("degradê") { Background = new LinearGradientBrush(Colors.Red, Colors.Blue, 0), Foreground = new SolidColorBrush(Colors.Red) { Opacity = 0.5 } });
        p.Inlines.Add(new LineBreak());
        foreach (string link in new[] { "https://exemplo.com/a", "file:///C:/a.pdf", "#_Toc1", "docs/manual.pdf", "www.exemplo.com" })
            p.Inlines.Add(new Hyperlink(new Run("link colado")) { NavigateUri = new Uri(link, UriKind.RelativeOrAbsolute) });
        rich.Blocks.Add(p);
        var table = new Table();
        table.Columns.Add(new TableColumn { Width = new GridLength(50) });
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run("célula"))) { ColumnSpan = 2 });
        var group = new TableRowGroup(); group.Rows.Add(row); table.RowGroups.Add(group);
        rich.Blocks.Add(table);
        Keeps("título, traços especiais, link e tabela colados sobrevivem", rich);

        var pasted = Doc();
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl;\red255\green0\blue0;}\f0\fs24 {\b b}{\cf1\highlight1 c}{\super s}{\field{\*\fldinst HYPERLINK ""http://x.com""}{\fldrslt link}}\par\trowd\cellx1000 a\cell\row\pard{\pntext\f0 \'B7\tab}{\*\pn\pnlvlblt}\li720 item\par}";
        using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
            new TextRange(pasted.ContentStart, pasted.ContentEnd).Load(ms, DataFormats.Rtf);
        Keeps("texto colado de outro programa sobrevive", pasted);

        const string ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        string S(string body) => $"<Section {ns}>{body}</Section>";
        var bad = new Dictionary<string, string>
        {
            ["ObjectDataProvider"] = S("<Section.Resources><ObjectDataProvider x:Key=\"a\" ObjectType=\"{x:Type Section}\" MethodName=\"Start\"/></Section.Resources>"),
            ["ResourceDictionary"] = S("<Section.Resources><ResourceDictionary Source=\"\\\\h\\s\\r.xaml\"/></Section.Resources>"),
            ["x:Static"] = S("<Paragraph><Run Text=\"{x:Static Member}\"/></Paragraph>"),
            ["extensão de marcação"] = S("<Paragraph Foreground=\"{DynamicResource a}\"/>"),
            ["imagem"] = S("<Paragraph><InlineUIContainer><Image Source=\"\\\\h\\s\\i.png\"/></InlineUIContainer></Paragraph>"),
            ["pincel de imagem"] = S("<Paragraph><Paragraph.Background><ImageBrush ImageSource=\"\\\\h\\i\"/></Paragraph.Background></Paragraph>"),
            ["cursor em rede"] = S("<Paragraph Cursor=\"\\\\h\\s\\c.cur\"/>"),
            ["fonte em rede"] = S("<Paragraph FontFamily=\"\\\\h\\s\\#F\"/>"),
            ["fonte por endereço"] = S("<Paragraph FontFamily=\"Arial, http://h/#F\"/>"),
            ["perfil de cor"] = S("<Paragraph Foreground=\"ContextColor file://h/p.icc 1,0,0,0\"/>"),
            ["cor escrita como texto"] = S("<Paragraph><Paragraph.Foreground>ContextColor file://h/p.icc 1,0</Paragraph.Foreground></Paragraph>"),
            ["xml:base"] = $"<Section {ns} xml:base=\"file://h/\"/>",
            ["outro namespace"] = "<Process xmlns=\"clr-namespace:System.Diagnostics;assembly=System.Diagnostics.Process\"/>",
            ["DTD"] = "<!DOCTYPE a [<!ENTITY e \"x\">]>" + S("<Paragraph>&e;</Paragraph>"),
            ["XML quebrado"] = "<Section"
        };
        var passed = bad.Where(b => NoteXaml.Safe(b.Value)).Select(b => b.Key).ToList();
        Check("XAML que age sozinho é recusado", passed.Count == 0, string.Join(", ", passed));
    }
}
