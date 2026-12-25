using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace TzOrbity.Tests;

static partial class Program
{
    static void SecurityNetTests()
    {
        Console.WriteLine("segurança: rede, agenda e textos vindos de fora");

        // ---- só a internet pública ----
        string[] closed =
        {
            "127.0.0.1", "127.8.9.1", "0.0.0.0", "0.1.2.3", "10.0.0.1", "100.64.0.1", "100.127.255.255", "169.254.169.254",
            "172.16.0.1", "172.31.255.255", "192.0.0.8", "192.168.1.1", "198.18.0.1", "198.19.255.255", "224.0.0.1",
            "240.0.0.1", "255.255.255.255", "::", "::1", "fe80::1", "fec0::1", "fc00::1", "fd12:3456::1", "ff02::1",
            "::ffff:127.0.0.1", "::ffff:192.168.0.1", "2002:7f00:1::", "2002:c0a8:101::", "64:ff9b::10.0.0.1", "64:ff9b:1::1"
        };
        string[] open =
        {
            "8.8.8.8", "1.1.1.1", "100.63.255.255", "100.128.0.1", "172.15.0.1", "172.32.0.1", "192.0.1.1", "198.17.0.1",
            "198.20.0.1", "223.255.255.255", "2606:4700::1111", "::ffff:8.8.8.8", "2002:808:808::", "64:ff9b::8.8.8.8"
        };
        var wrong = closed.Where(a => PublicWeb.IsPublic(IPAddress.Parse(a)))
            .Concat(open.Where(a => !PublicWeb.IsPublic(IPAddress.Parse(a)))).ToArray();
        Check("endereços locais, reservados e públicos são separados certo", wrong.Length == 0, string.Join(" ", wrong));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new HttpClient(PublicWeb.Handler()) { Timeout = TimeSpan.FromSeconds(5) };
            foreach (string host in new[] { "127.0.0.1", "localhost" })
            {
                bool refused = false;
                try { Task.Run(() => client.GetAsync($"http://{host}:{port}/")).GetAwaiter().GetResult().Dispose(); }
                catch (HttpRequestException) { refused = true; }
                catch (TaskCanceledException) { }
                Check($"o cliente das capas não conecta em {host}", refused && !listener.Pending());
            }
        }
        finally { listener.Stop(); }

        // ---- proxy local (antivírus, empresa) ----
        {
            string Through(string url)
            {
                // Uma porta por caso: o cliente tenta de novo quando a conexão cai, e a sobra contaria no caso seguinte.
                var proxy = new TcpListener(IPAddress.Loopback, 0);
                proxy.Start();
                using var handler = PublicWeb.Handler();
                handler.UseProxy = true;
                handler.Proxy = new WebProxy($"http://127.0.0.1:{((IPEndPoint)proxy.LocalEndpoint).Port}");
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
                var get = Task.Run(() => client.GetAsync(url));
                var clock = Stopwatch.StartNew();
                while (!proxy.Pending() && !get.IsCompleted && clock.Elapsed.TotalSeconds < 5) Thread.Sleep(5);
                string line = "";
                if (proxy.Pending())
                {
                    using var peer = proxy.AcceptTcpClient();
                    line = new System.IO.StreamReader(peer.GetStream()).ReadLine() ?? "";
                }
                try { get.GetAwaiter().GetResult().Dispose(); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
                finally { proxy.Stop(); }
                return line;
            }
            string sent = Through("https://capas.example/a.jpg");
            Check("as capas funcionam atrás de um proxy local", sent.StartsWith("CONNECT capas.example:443", StringComparison.Ordinal), sent);
            var leaked = new[] { "https://127.0.0.1/", "https://192.168.0.1/", "https://[::1]/", "https://localhost/" }.Where(u => Through(u) != "").ToArray();
            Check("pelo proxy, o endereço local escrito direto é recusado", leaked.Length == 0, string.Join(" ", leaked));
        }

        using (var handler = PublicWeb.Handler())
            Check("sem cookies e com poucos redirecionamentos", !handler.UseCookies && handler.MaxAutomaticRedirections == 5);

        Check("domínio parecido não vira plataforma",
            new[] { "https://amazon.golpe.com/video", "https://starplus.golpe.com/", "https://www.amazon.com.golpe.com/video" }
                .All(u => YouTubeArt.PlatformFromUrl(u) == VideoPlatform.None));
        Check("Amazon de outros países e Star+ continuam valendo",
            YouTubeArt.PlatformFromUrl("https://www.amazon.co.uk/gp/video/detail/1") == VideoPlatform.PrimeVideo
            && YouTubeArt.PlatformFromUrl("https://www.starplus.com/pt-br") == VideoPlatform.StarPlus);
        Check("og:image em http é promovida para https",
            YouTubeArt.FindMetaImage("<meta property=\"og:image\" content=\"http://img.example/capa.jpg\">", "https://vimeo.com/1") == "https://img.example/capa.jpg");
        Check("página só por https", YouTubeArt.ToHttps("http://vimeo.com/1") == "https://vimeo.com/1"
            && YouTubeArt.ToHttps("ftp://vimeo.com/1") == null && YouTubeArt.ToHttps("file:///c:/x") == null);

        // ---- agenda ----
        var from = new DateTime(2026, 3, 1);
        var to = new DateTime(2026, 3, 30);
        string Event(string body) => "BEGIN:VEVENT\r\n" + body + "\r\nEND:VEVENT\r\n";
        string good = Event("UID:bom\r\nSUMMARY:Bom\r\nDTSTART:20260310T090000\r\nDTEND:20260310T100000");
        (string Name, string Body)[] broken =
        {
            ("duração W", "DTSTART:20260311T090000\r\nDURATION:W"),
            ("duração PW", "DTSTART:20260311T090000\r\nDURATION:PW"),
            ("duração enorme", "DTSTART:20260311T090000\r\nDURATION:P999999999999D"),
            ("fim no ano 9999", "DTSTART:10010101T000000\r\nDTEND:99991231T235959"),
            ("início no ano 9999", "DTSTART:99991231T230000"),
            ("dia inteiro no ano 9999", "DTSTART;VALUE=DATE:99991231"),
            ("início no ano 9999 com fuso", "DTSTART;TZID=Asia/Tokyo:99991231T235959"),
            ("repetição no ano 9999", "DTSTART:99991231T230000\r\nRRULE:FREQ=DAILY;COUNT=5"),
            ("repetição sem fim no ano 1001", "DTSTART:10010101T000000\r\nDTEND:99991231T000000\r\nRRULE:FREQ=YEARLY"),
            ("exceção no ano 9999", "UID:bom\r\nRECURRENCE-ID:20260101T090000\r\nDTSTART:99991231T230000"),
        };
        foreach (var (name, body) in broken)
        {
            List<CalEvent>? events = null;
            string? error = null;
            try { events = CalendarService.ParseIcs("BEGIN:VCALENDAR\r\n" + Event(body) + good + "END:VCALENDAR", "t", from, to); }
            catch (Exception e) { error = e.GetType().Name; }
            Check($"evento estragado ({name}) não derruba o bom", events?.Any(e => e.Title == "Bom") == true, error);
        }

        var clock = Stopwatch.StartNew();
        var folded = CalendarService.ParseIcs(Event("DTSTART:20260310T090000\r\nSUMMARY:x\r\nDESCRIPTION:a"
            + string.Concat(Enumerable.Repeat("\r\n bbbbbbbbbbbbbbbbbbbb", 200_000))), "t", from, to);
        Check("200 mil linhas de continuação são juntadas depressa", folded.Count == 1 && clock.Elapsed.TotalSeconds < 10, clock.Elapsed.ToString());

        clock.Restart();
        string hostile = string.Concat(Enumerable.Range(0, 5000).Select(i =>
            Event($"UID:h{i}\r\nDTSTART:10010101T000000\r\nRRULE:FREQ=DAILY;COUNT=2147483647")));
        var walked = CalendarService.ParseIcs(good + hostile, "t", from, to);
        Check("COUNT hostil termina depressa e não perde o evento comum",
            walked.Any(e => e.Title == "Bom") && clock.Elapsed.TotalSeconds < 15, clock.Elapsed.ToString());

        var many = CalendarService.ParseIcs(string.Concat(Enumerable.Range(0, 25_000).Select(_ => good)), "t", from, to);
        Check("o total de eventos tem teto", many.Count == 20_000, many.Count.ToString());

        var wide = CalendarService.ParseIcs(Event($"DTSTART:20260310T090000\r\nSUMMARY:{new string('t', 5000)}\r\nLOCATION:{new string('l', 5000)}"), "t", from, to);
        Check("título e local longos são cortados", wide.Count == 1 && wide[0].Title.Length == 500 && wide[0].Location.Length == 500);

        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            bool stopped = false;
            try { CalendarService.ParseIcs(good, "t", cancelled.Token); }
            catch (OperationCanceledException) { stopped = true; }
            Check("busca cancelada para a leitura", stopped);
        }

        string Source(string url) => CalendarService.SourceSnapshot(new[] { url })[0];
        Check("http da internet vira https",
            Source("http://calendar.example.com/a.ics?k=1") == "https://calendar.example.com/a.ics?k=1"
            && Source("HTTP://calendar.example.com:80/a.ics") == "https://calendar.example.com/a.ics"
            && Source("http://calendar.example.com:8080/a.ics") == "https://calendar.example.com:8080/a.ics"
            && Source("http://8.8.8.8/a.ics") == "https://8.8.8.8/a.ics"
            && Source("webcal://calendar.example.com/a.ics") == "https://calendar.example.com/a.ics");
        var home = new[]
        {
            "http://localhost:5232/a.ics", "http://127.0.0.1/a.ics", "http://192.168.0.10/a.ics", "http://[::1]:80/a.ics",
            "http://[fd00::2]/a.ics", "http://nas/a.ics", "http://nas.local/a.ics", "http://nas.lan/a.ics",
            "http://nas.home.arpa/a.ics", "http://nas.internal/a.ics", "http://nas.fritz.box/a.ics", "http://nas.localdomain/a.ics"
        };
        Check("na rede de casa o http continua", home.All(u => Source(u) == u), string.Join(" ", home.Where(u => Source(u) != u)));

        var huge = new CalEvent { Title = new string('\uffff', 60_000), Start = from.AddHours(9) };
        string? failure = null;
        try { AgendaView.InkOf(huge); }
        catch (Exception e) { failure = e.GetType().Name; }
        Check("título enorme não estoura a cor do compromisso", failure == null, failure);

        clock.Restart();
        var (title, artist) = LyricsService.Clean(string.Concat(Enumerable.Repeat("(live", 100_000)), new string(' ', 100_000) + "x");
        Check("título armado é limpo depressa", title.Length <= 300 && artist.Length <= 300 && clock.Elapsed.TotalSeconds < 5, clock.Elapsed.ToString());
    }
}
