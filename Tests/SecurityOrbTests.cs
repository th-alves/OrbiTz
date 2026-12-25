using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;
using TzOrbity;

namespace TzOrbity.Tests;

static partial class Program
{
    static void SecurityOrbTests()
    {
        Console.WriteLine("Segurança do Orb: PC bloqueado, perguntas esquecidas e o que não pode vazar");
        AwayTests();
        Check("um \" @ \" no título é um grupo; com dois não dá para saber, e não há resposta rápida",
            WhatsApp.Chat(WhatsApp.AppId, "Ana @ Família") == "Família" && WhatsApp.Chat(WhatsApp.AppId, "Fulano @ x @ Mãe") == ""
            && WhatsApp.Chat(WhatsApp.AppId, "Fulano @ x @ Mãe (2 mensagens)") == "");

        string one = JsonSerializer.Serialize(new { choices = new[] { new { message = new { tool_calls = new[] { "oi", "oi!", "tchau" }.Select(t => new { type = "function", function = new { name = "mensagem", arguments = $"{{\"para\":\"Ana\",\"texto\":\"{t}\"}}" } }) } } } });
        var read = OrbBrain.Read(one, new Dictionary<string, string>());
        Check("numa resposta só, a mesma pessoa recebe uma mensagem, e toda chamada continua com resultado", read.Commands.Count == 1 && read.Calls.Count == 3, $"{read.Commands.Count}/{read.Calls.Count}");

        // A câmera de mentira: liga sem aparelho nenhum.
        Svc.Camera.FixtureFrame(Shot.SyntheticFrame(64, 48));
        new MirrorPage().Sleep();
        Check("com o PC bloqueado o Espelho desliga a câmera", !Svc.Camera.Requested);
        Svc.Camera.FixtureFrame(null);

        var s = Settings.Current;
        var ai0 = (s.OrbAi, s.OrbAiUrl, s.OrbAiModel, s.OrbAiVoice);
        var (launch, search, installed, grace, life) = (WhatsApp.Launch, WhatsApp.Search, WhatsApp.Installed, OrbService.Grace, OrbService.PendingLife);
        var contacts = Svc.Contacts.Items;
        string previous = Settings.DataDir, dir = TempDir();
        Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            var sent = new List<(string Who, string Text)>();
            var result = new WhatsAppFound(WhatsAppPick.Sent, Array.Empty<string>(), "Bia");
            WhatsApp.Installed = () => true;
            WhatsApp.Launch = _ => { };
            WhatsApp.Search = (who, exact, text, open, _) => { sent.Add((exact ?? who, text)); open(); return Task.FromResult(result); };
            OrbService.Grace = TimeSpan.Zero;
            Svc.Contacts.Replace(Array.Empty<Contact>());

            var web = new FakeAi();
            var ai = new OrbAi(web);
            var orb = new OrbService { Ai = () => ai, Execute = _ => Task.FromResult(("feito", "")) };
            void Write(string text) => orb.WriteAsync(text).GetAwaiter().GetResult();
            s.OrbAi = "";

            OrbService.PendingLife = TimeSpan.FromMilliseconds(60);
            Write("manda mensagem pra Bia");
            int repaints = 0;
            void Repaint() => repaints++;
            orb.Changed += Repaint;
            for (int i = 0; i < 200 && repaints == 0; i++) { Thread.Sleep(5); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); }
            orb.Changed -= Repaint;
            Check("a pergunta esquecida vence e a tela é avisada", orb.Pending == null && repaints > 0);
            Write("silenciar o grupo, tá?");
            Check("o que se escreve depois do prazo não é mandado", sent.Count == 0);

            OrbService.PendingLife = life;
            Write("manda mensagem pra Bia"); Write("chego já");
            Check("respondida a tempo, a mensagem sai", sent is [("Bia", var typedText)] && typedText.Equals("chego já", StringComparison.OrdinalIgnoreCase), string.Join(",", sent));
            sent.Clear();
            Write("manda mensagem pra Bia"); orb.Cancel();
            Check("cancelar esquece a pergunta", orb.Pending == null);
            Write("manda mensagem pra Bia"); orb.Sleep(true);
            Check("bloquear o PC também", orb.Pending == null);
            orb.Sleep(false);

            // Por voz.
            s.OrbAi = "groq"; ai.SetKey("chave-de-teste");
            byte[] wav = SpeechGate.Wav(new byte[3200], 16000);
            void Said(string text) => web.Replies.Enqueue((200, JsonSerializer.Serialize(new { text })));
            void Speak(bool unsure = false) => orb.AskAsync(null, wav, null, unsure).GetAwaiter().GetResult();

            Write("manda mensagem pra Bia");
            Said("o jogo começa às nove"); web.Says(OrbBrain.NotMine); Speak(true);
            Check("fala ouvida sem o chamado não vira o texto da mensagem", sent.Count == 0 && orb.Pending is { Who: "Bia" }, string.Join(",", sent));
            Said("chego já"); Speak();
            Check("a resposta dada à pergunta vira", sent is [("Bia", var said)] && said.Equals("chego já", StringComparison.OrdinalIgnoreCase), string.Join(",", sent));
            orb.Rest(); sent.Clear(); web.Replies.Clear();

            foreach (bool byAi in new[] { false, true })
            {
                result = new(WhatsAppPick.Several, new[] { "Caio Lima", "Caio Prado" });
                if (byAi) { Said("avisa o Caio que cheguei"); web.Calls(("mensagem", "{\"para\":\"Caio\",\"texto\":\"Cheguei\"}")); }
                else Said("manda um oi pro Caio");
                Speak();
                Check($"\"qual Caio?\" por voz ouve a resposta direta{(byAi ? ", também quando foi a IA que mandou" : "")}", orb is { Attentive: true, Brief: false, Pending.Options.Count: 2 });
                sent.Clear();
                result = new(WhatsAppPick.Sent, Array.Empty<string>(), "Caio Prado");
                Said("Caio Prado"); Speak();
                Check("e o nome dito escolhe", sent is [("Caio Prado", _)], string.Join(",", sent));
                orb.Rest(); sent.Clear(); web.Replies.Clear();
            }

            result = new(WhatsAppPick.Sent, Array.Empty<string>(), "Ana");
            web.Asked.Clear();
            web.Calls(("mensagem", "{\"para\":\"Ana\",\"texto\":\"Oi\"}"), ("mensagem", "{\"para\":\"Ana\",\"texto\":\"Oi de novo\"}")); web.Says(OrbBrain.NotMine);
            Write("avisa a Ana que cheguei e manda outro oi");
            Check("a IA insistindo não manda duas vezes, e a pergunta seguinte leva as duas chamadas", sent.Count == 1 && web.Asked.Count == 2
                && web.Asked[1].Body.Split("\"tool_call_id\"").Length == 3, $"{sent.Count}/{web.Asked.Count}");

            // O histórico só volta para quem respondeu.
            orb.NewChat(); web.Says("Paris."); Write("qual a capital da França");
            s.OrbAi = "gemini"; ai.SetKey("g");
            web.Says("Não sei."); Write("e a de Portugal");
            Check("trocar de IA não leva a conversa para a outra", !web.Asked[^1].Body.Contains("Paris.") && !web.Asked[^1].Body.Contains("qual a capital"));
            s.OrbAi = "groq";
            web.Says("Roma."); Write("e a da Itália");
            Check("a mesma IA continua com o que ela respondeu", web.Asked[^1].Body.Contains("Paris.") && !web.Asked[^1].Body.Contains("Portugal"));
            s.OrbAi = "custom"; s.OrbAiModel = "m"; s.OrbAiVoice = "";
            s.OrbAiUrl = "https://um.exemplo/v1"; orb.NewChat(); web.Says("Um."); Write("primeira pergunta");
            s.OrbAiUrl = "https://outro.exemplo/v1"; web.Says("Dois."); Write("segunda pergunta");
            Check("nem de um endereço próprio para outro", !web.Asked[^1].Body.Contains("primeira pergunta"));

            // O link leva o texto e o número: não pode parar no registro.
            s.OrbAi = "";
            WhatsApp.Launch = link => throw new System.ComponentModel.Win32Exception(2, "não abriu " + link);
            var failed = WhatsApp.SendAsync("11 91234-5678", "segredo-do-teste", null, CancellationToken.None).GetAwaiter().GetResult();
            string log = File.ReadAllText(Path.Combine(dir, "log.txt"));
            Check("o erro ao abrir o WhatsApp não leva o link para o registro", failed.Title == "Não foi possível abrir o WhatsApp"
                && log.Contains("Win32Exception") && !log.Contains("segredo-do-teste") && !log.Contains("whatsapp://") && !log.Contains("91234"));
            orb.ShutdownAsync().GetAwaiter().GetResult();
        }
        finally
        {
            (WhatsApp.Launch, WhatsApp.Search, WhatsApp.Installed, OrbService.Grace, OrbService.PendingLife) = (launch, search, installed, grace, life);
            (s.OrbAi, s.OrbAiUrl, s.OrbAiModel, s.OrbAiVoice) = ai0;
            Svc.Contacts.Replace(contacts);
            Settings.DataDir = previous;
        }
    }

    static void AwayTests()
    {
        var away = new AwayState();
        away.Session(SessionSwitchReason.SessionLock);
        Check("bloqueado, ligar o carregador não acorda", away.Power(PowerModes.StatusChange) && away.Away);
        away.Power(PowerModes.Suspend);
        Check("nem acordar na tela de bloqueio", away.Power(PowerModes.Resume));
        Check("outro aviso de sessão também não", away.Session(SessionSwitchReason.SessionLogon) && away.Session(SessionSwitchReason.SessionRemoteControl));
        Check("desbloquear acorda", !away.Session(SessionSwitchReason.SessionUnlock));
        away.Power(PowerModes.Suspend);
        Check("suspenso e desbloqueado, mesmo sem o aviso de retomada, acorda", away.Away && !away.Session(SessionSwitchReason.SessionUnlock));
        away.Power(PowerModes.Suspend);
        Check("sem o aviso de retomada, o próximo aviso de energia acorda a ilha", !away.Power(PowerModes.StatusChange));
        away.Power(PowerModes.Suspend);
        Check("suspender e retomar sem bloqueio volta ao normal", !away.Power(PowerModes.Resume) && !away.Power(PowerModes.StatusChange));
        away.Session(SessionSwitchReason.SessionLock); away.Session(SessionSwitchReason.RemoteDisconnect);
        Check("reconectar não desbloqueia", away.Session(SessionSwitchReason.RemoteConnect) && !away.Session(SessionSwitchReason.SessionUnlock));
        away.Session(SessionSwitchReason.ConsoleDisconnect);
        Check("desbloquear não reconecta", away.Session(SessionSwitchReason.SessionUnlock) && !away.Session(SessionSwitchReason.ConsoleConnect));
    }
}
