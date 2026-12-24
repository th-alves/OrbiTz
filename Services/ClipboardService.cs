namespace TzOrbity;

public enum ClipKind { Text, Image, Files }

public sealed class ClipItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipKind Kind { get; set; }
    public string Text { get; set; } = "";               // texto, ou caminhos (um por linha) para arquivos
    public string ImagePath { get; set; } = "";          // PNG em %AppData%\TzOrbity\clips (só itens fixados são gravados em disco)
    public bool Pinned { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
    [System.Text.Json.Serialization.JsonIgnore] public BitmapSource? Image { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Preview => Kind switch
    {
        ClipKind.Image => "Imagem",
        ClipKind.Files => string.Join(", ", Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(p => System.IO.Path.GetFileName(p.TrimEnd('\\', '/')))),
        _ => Text
    };
}

/// <summary>
/// Histórico da área de transferência (texto, imagens e arquivos) com itens fixáveis.
/// Privacidade: o histórico comum fica só na memória (some ao sair); apenas o que você FIXA é gravado em disco.
/// Conteúdo que gerenciadores de senha marcam como "não incluir no histórico" é ignorado.
/// </summary>
public sealed class ClipboardService
{
    const int MaxText = 50_000, MaxImages = 8, MaxPinned = 30;
    readonly JsonStore<List<ClipItem>> _store = new("clipboard");
    public ObservableCollection<ClipItem> Items { get; } = new();
    public event Action? Changed;
    uint _own;     // número da última cópia feita pelo próprio app
    bool _vaultUnreadable, _dirty;
    readonly HashSet<string> _deleteAfterCommit = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<ClipboardService> DirtyVaults = new();
    bool _started;

    static string ClipDir => System.IO.Path.Combine(Settings.DataDir, "clips");
    /// <summary>Índice dos fixados, cifrado com DPAPI (CurrentUser). Antes era clipboard.json em claro.</summary>
    static string VaultPath => System.IO.Path.Combine(Settings.DataDir, "clipboard.bin");
    static Dispatcher Ui => Application.Current.Dispatcher;

    public void Start()
    {
        if (_started) return;
        _started = true;
        var pinned = new List<ClipItem>();
        try
        {
            if (File.Exists(VaultPath))
                pinned = JsonSerializer.Deserialize<List<ClipItem>>(Dpapi.Unprotect(File.ReadAllBytes(VaultPath)), Settings.JsonOpt) ?? new();
            else
                pinned = _store.Data;                    // formato antigo (texto em claro): migra ao regravar
        }
        catch (Exception e) { _vaultUnreadable = true; Log.Write(e); return; }

        foreach (var it in pinned)
        {
            if (it.Kind == ClipKind.Image)
            {
                if (!Guid.TryParseExact(it.Id, "N", out _)) { _vaultUnreadable = true; continue; }
                it.ImagePath = Path.Combine(ClipDir, it.Id + ".png");
                it.Image = LoadPng(it.ImagePath);
                if (it.Image == null) { _vaultUnreadable = true; continue; }
            }
            else it.ImagePath = "";
            it.Pinned = true;
            Items.Add(it);
        }
        if (!_vaultUnreadable && !File.Exists(VaultPath) && Items.Count > 0) Persist();
        if (!_vaultUnreadable && File.Exists(VaultPath) && !Settings.Ephemeral)
            RetryOrphanCleanup();
    }

    void RetryOrphanCleanup()
    {
        if (!Directory.Exists(ClipDir)) return;
        var referenced = Items.Where(i => i.Pinned && i.Kind == ClipKind.Image)
            .Select(i => i.ImagePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFiles(ClipDir, "*.png"))
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _) && !referenced.Contains(path))
                try { File.Delete(path); }
                catch (Exception e) { _deleteAfterCommit.Add(path); Log.Write(e); }
        if (_deleteAfterCommit.Count > 0) { _dirty = true; DirtyVaults.Add(this); }
    }

    public bool Enabled => Settings.Current.ClipboardHistoryEnabled && Settings.Current.IsOn("clipboard");

    // ---------------- captura ----------------
    /// <summary>Chamado quando o Windows avisa que a área de transferência mudou (WM_CLIPBOARDUPDATE).</summary>
    public void OnSystemUpdate()
    {
        if (!Enabled) return;
        if (Native.GetClipboardSequenceNumber() == _own) return;     // o aviso é da nossa própria cópia
        _ = ReadWithRetryAsync();
    }

    async Task ReadWithRetryAsync()
    {
        for (int i = 0; i < 6; i++)
        {
            try { if (Enabled) Read(); return; }
            catch (System.Runtime.InteropServices.COMException) { await Task.Delay(60 + i * 40); }   // outro app está com a área aberta
            catch (Exception e) { Log.Write(e); return; }
        }
    }

    bool Read()
    {
        var data = Clipboard.GetDataObject();
        if (data == null || Excluded(data)) return false;

        if (Clipboard.ContainsFileDropList())
        {
            var l = Clipboard.GetFileDropList().Cast<string>().ToList();
            if (l.Count > 0) { Push(new ClipItem { Kind = ClipKind.Files, Text = string.Join("\n", l) }); return true; }
        }
        if (Clipboard.ContainsText())
        {
            var t = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(t)) return false;
            if (t.Length > MaxText) t = t[..MaxText];
            Push(new ClipItem { Kind = ClipKind.Text, Text = t });
            return true;
        }
        if (Clipboard.ContainsImage())
        {
            var img = Clipboard.GetImage();
            if (img == null) return false;
            if (img.CanFreeze) img.Freeze();
            Push(new ClipItem { Kind = ClipKind.Image, Image = img, Text = $"{img.PixelWidth}×{img.PixelHeight}" });
            return true;
        }
        return false;
    }

    /// <summary>Gerenciadores de senha pedem para o conteúdo não entrar em históricos: respeitamos.</summary>
    static bool Excluded(IDataObject d)
    {
        try
        {
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
            if (d.GetDataPresent("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is MemoryStream ms)
            {
                var b = new byte[4]; int n = ms.Read(b, 0, 4);
                if (n == 4 && BitConverter.ToInt32(b, 0) == 0) return true;
            }
        }
        catch { }
        return false;
    }

    static bool Same(ClipItem a, ClipItem b) =>
        a.Kind == b.Kind && (a.Kind == ClipKind.Image ? a.Text == b.Text && SameImage(a.Image, b.Image) : a.Text == b.Text);

    static bool SameImage(BitmapSource? a, BitmapSource? b)
    {
        if (a == null || b == null || a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return false;
        try
        {   // compara uma amostra de pixels (barato e suficiente para evitar duplicatas)
            int w = Math.Min(8, a.PixelWidth), h = Math.Min(8, a.PixelHeight);
            var ra = new byte[w * h * 4]; var rb = new byte[w * h * 4];
            var fa = new FormatConvertedBitmap(a, PixelFormats.Bgra32, null, 0); var fb = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            fa.CopyPixels(new Int32Rect(0, 0, w, h), ra, w * 4, 0); fb.CopyPixels(new Int32Rect(0, 0, w, h), rb, w * 4, 0);
            return ra.AsSpan().SequenceEqual(rb);
        }
        catch { return false; }
    }

    void Push(ClipItem it)
    {
        Ui.Invoke(() =>
        {
            var dup = Items.FirstOrDefault(x => Same(x, it));
            if (dup != null)
            {
                dup.Time = DateTime.Now;                        // já existe: só sobe para o topo (mantém o "fixado")
                if (!dup.Pinned) { Items.Remove(dup); Items.Insert(FirstUnpinned(), dup); }
            }
            else Items.Insert(FirstUnpinned(), it);
            Trim();
            Changed?.Invoke();
        });
    }

    int FirstUnpinned() { int i = 0; while (i < Items.Count && Items[i].Pinned) i++; return i; }

    void Trim()
    {
        int max = Math.Clamp(Settings.Current.ClipboardMax, 5, 200);
        var loose = Items.Where(x => !x.Pinned).ToList();
        foreach (var x in loose.Skip(max)) Items.Remove(x);
        foreach (var x in Items.Where(x => !x.Pinned && x.Kind == ClipKind.Image).Skip(MaxImages).ToList()) Items.Remove(x);
    }

    // ---------------- ações ----------------
    public void TogglePin(ClipItem it)
    {
        if (_vaultUnreadable)
        {
            if (Application.Current != null) Hub.Notify("Área de transferência", "Cofre indisponível", "Reabra o TzOrbity para tentar ler os itens fixados.");
            return;
        }
        if (!it.Pinned && Items.Count(x => x.Pinned) >= MaxPinned) return;
        it.Pinned = !it.Pinned;
        Items.Remove(it);
        if (it.Pinned) Items.Insert(0, it); else Items.Insert(FirstUnpinned(), it);
        if (it.Pinned && it.Kind == ClipKind.Image) SavePng(it);
        if (!it.Pinned && it.Kind == ClipKind.Image) DeletePng(it);
        Persist(); Changed?.Invoke();
    }

    public void Remove(ClipItem it)
    {
        if (_vaultUnreadable && it.Pinned) return;
        Items.Remove(it);
        if (it.Kind == ClipKind.Image) DeletePng(it);
        if (it.Pinned) Persist();
        Changed?.Invoke();
    }

    /// <summary>Apaga o histórico, mantendo os itens fixados.</summary>
    public void ClearUnpinned()
    {
        foreach (var x in Items.Where(x => !x.Pinned).ToList()) Items.Remove(x);
        Changed?.Invoke();
    }

    /// <summary>Recarrega as prévias das imagens fixadas (o repouso profundo solta os bitmaps).</summary>
    public void EnsurePinnedImages()
    {
        foreach (var it in Items)
        {
            if (!it.Pinned || it.Kind != ClipKind.Image || it.Image != null || it.ImagePath.Length == 0) continue;
            it.Image = LoadPng(it.ImagePath);
            if (it.Image == null) _vaultUnreadable = true;
        }
    }

    /// <summary>Solta os bitmaps das imagens fixadas (recarregados ao abrir a Prateleira/copiar).</summary>
    public void ReleasePinnedImages()
    {
        foreach (var it in Items)
            if (it.Pinned && it.Kind == ClipKind.Image) it.Image = null;
    }

    /// <summary>Coloca o item de volta na área de transferência (sem criar uma duplicata no histórico).</summary>
    public bool Copy(ClipItem it)
    {
        try
        {
            if (it.Kind == ClipKind.Image && it.Image == null && it.Pinned && it.ImagePath.Length > 0)
                it.Image = LoadPng(it.ImagePath);
            if (it.Kind == ClipKind.Image && it.Image == null) return false;
            switch (it.Kind)
            {
                case ClipKind.Text: Clipboard.SetText(it.Text); break;
                case ClipKind.Image: Clipboard.SetImage(FullImage(it)); break;
                case ClipKind.Files:
                    var sc = new System.Collections.Specialized.StringCollection();
                    foreach (var p in it.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) sc.Add(p);
                    Clipboard.SetFileDropList(sc); break;
            }
            _own = Native.GetClipboardSequenceNumber();
            it.Time = DateTime.Now;
            if (!it.Pinned && Items.Remove(it)) Items.Insert(FirstUnpinned(), it);
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Log.Write(e); return false; }
    }

    /// <summary>A fixada guarda só uma prévia na memória: copiar entrega a imagem inteira, do disco.</summary>
    static BitmapSource FullImage(ClipItem it) =>
        it.Pinned && it.ImagePath.Length > 0 && it.Text != $"{it.Image!.PixelWidth}×{it.Image.PixelHeight}" ? LoadPng(it.ImagePath, true) ?? it.Image : it.Image!;

    // ---------------- disco (somente fixados) ----------------
    void Persist()
    {
        if (Settings.Ephemeral) return;
        if (_vaultUnreadable) throw new IOException("Cofre de fixados indisponível.");
        _dirty = true;
        DirtyVaults.Add(this);
        _store.Data.Clear();
        _store.Data.AddRange(Items.Where(x => x.Pinned && !PendingImages.ContainsKey(x.ImagePath)));
        try
        {
            Directory.CreateDirectory(Settings.DataDir);
            var json = JsonSerializer.SerializeToUtf8Bytes(_store.Data, Settings.JsonOpt);
            AtomicFile.Write(VaultPath, Dpapi.Protect(json));
            File.Delete(VaultPath + ".bak");
            var legacy = System.IO.Path.Combine(Settings.DataDir, "clipboard.json");
            if (File.Exists(legacy)) File.Delete(legacy);   // não deixa a cópia em claro para trás
            foreach (string path in _deleteAfterCommit.ToArray())
            {
                // Uma gravação pode ter falhado antes de criar a pasta ou o PNG.
                // A ausência do caminho encerra a exclusão; bloqueios reais continuam pendentes.
                try { File.Delete(path); }
                catch (DirectoryNotFoundException) { }
                _deleteAfterCommit.Remove(path);
            }
            _dirty = false;
            DirtyVaults.Remove(this);
        }
        catch (Exception e) { Log.Write(e); }
    }

    // Só o dispatcher altera o índice. O worker grava a imagem antes de publicar a referência.
    static readonly Dictionary<string, (ClipboardService Owner, Task Work)> PendingImages = new();

    public static void WaitForImages()
    {
        Exception? failure = null;
        foreach (var (path, entry) in PendingImages.ToArray())
        {
            try
            {
                entry.Work.GetAwaiter().GetResult();
                PendingImages.Remove(path);
                entry.Owner.Persist();
            }
            catch (Exception e) { failure = e; }
        }
        foreach (var service in DirtyVaults.ToArray()) service.Persist();
        if (failure != null || DirtyVaults.Any(s => s._dirty))
            throw new IOException("Não foi possível gravar os itens fixados.", failure);
    }

    void SavePng(ClipItem it)
    {
        if (Settings.Ephemeral || it.Image == null || !Guid.TryParseExact(it.Id, "N", out _)) return;
        var img = it.Image;
        string path = it.ImagePath = Path.Combine(ClipDir, it.Id + ".png");
        _deleteAfterCommit.Remove(path);
        void Write()
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using var ms = new MemoryStream();
            enc.Save(ms);
            AtomicFile.Write(path, Dpapi.Protect(ms.ToArray()));
            File.Delete(path + ".bak");
        }

        Task work;
        try
        {
            if (img.IsFrozen) work = Task.Run(Write);
            else { Write(); return; }
        }
        catch (Exception e) { work = Task.FromException(e); }
        PendingImages[path] = (this, work);
        _ = FinishImageAsync(path, work, Dispatcher.CurrentDispatcher);
    }

    async Task FinishImageAsync(string path, Task work, Dispatcher dispatcher)
    {
        try
        {
            await work.ConfigureAwait(false);
            await dispatcher.InvokeAsync(() =>
            {
                if (PendingImages.TryGetValue(path, out var entry) && entry.Work == work)
                {
                    PendingImages.Remove(path);
                    Persist();
                }
            });
        }
        catch (OperationCanceledException) when (dispatcher.HasShutdownStarted) { }
        catch (Exception e) { Log.Write(e); }
    }

    void DeletePng(ClipItem it)
    {
        if (Settings.Ephemeral) return;
        if (PendingImages.Remove(it.ImagePath, out var pending))
            try { pending.Work.GetAwaiter().GetResult(); } catch (Exception e) { Log.Write(e); }
        if (it.ImagePath.Length > 0) _deleteAfterCommit.Add(it.ImagePath);
        it.ImagePath = "";
    }

    internal static BitmapSource? LoadPng(string path, bool full = false)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0) return null;
            // PNG em claro de uma build anterior começa com a assinatura; o resto é DPAPI.
            bool plain = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
            var data = plain ? bytes : Dpapi.Unprotect(bytes);
            var b = new BitmapImage();
            // Fixadas são só prévia de lista: decodificar em 1024 px evita dezenas de screenshots 4K na RAM
            // (o arquivo em disco continua no tamanho original e não é regravado a partir desta prévia).
            // A largura está no cabeçalho do PNG; imagem menor que a prévia fica como é.
            int width = data.Length > 20 ? System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) : 0;
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad;
            if (!full && width > 1024) b.DecodePixelWidth = 1024;
            b.StreamSource = new MemoryStream(data); b.EndInit(); b.Freeze();
            return b;
        }
        catch (Exception e) { Log.Write(e); return null; }
    }
}
