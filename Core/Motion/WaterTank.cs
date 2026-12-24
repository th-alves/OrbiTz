namespace TzOrbity;

/// <summary>
/// Um tanque de água visto por uma fila de janelas (as barras de cinco minutos) ou por uma só (o copo). Cada ponto da
/// superfície soma três coisas: o nível, que sobe ou desce quando a frente de água passa; a ondulação, que anda pelo
/// tanque inteiro, bate nas paredes e volta; e o mar de fundo, que só existe enquanto o tempo corre.
/// Alturas em fração da janela: 0 é o fundo, 1 é a borda de cima. Sem alocação depois de criado.
/// </summary>
public sealed class WaterTank
{
    const double Tick = 1 / 240d;            // passo fixo: a onda é a mesma a 60, 120 ou 30 quadros por segundo
    readonly double[] _level, _speed, _next, _wait, _aim, _wave, _flow, _flux;
    double _left, _swell, _swellTo, _time;
    readonly double _pace;
    int _wet;

    /// <param name="wave">Velocidade da crista em janelas por segundo; num recipiente estreito ela precisa ser menor.</param>
    public WaterTank(int windows, int nodes, double wave = Tz.Water.Wave)
    {
        _pace = wave;
        Windows = windows;
        Nodes = nodes;
        int n = windows * nodes;
        _level = new double[n]; _speed = new double[n]; _next = new double[n]; _wait = new double[n];
        _aim = new double[n]; _wave = new double[n]; _flow = new double[n]; _flux = new double[n + 1];
    }

    public int Windows { get; }
    /// <summary>Pontos por janela, do canto esquerdo ao direito dela.</summary>
    public int Nodes { get; }
    /// <summary>Janelas cheias ou enchendo.</summary>
    public int Filled { get; private set; }
    /// <summary>Altura pedida nas janelas cheias.</summary>
    public double Level { get; private set; }
    /// <summary>Ainda há água andando, sem contar o mar de fundo.</summary>
    public bool Moving { get; private set; }
    /// <summary>Força atual do mar de fundo, de 0 a 1.</summary>
    public double Swell => _swell;
    /// <summary>Janelas que ainda têm água, contando as que estão esvaziando.</summary>
    public int Wet => Math.Max(Filled, _wet);

    /// <summary>
    /// Leva as primeiras <paramref name="windows"/> janelas à altura <paramref name="level"/> e esvazia as outras. A água
    /// entra a partir da última janela cheia, sai de trás para a frente e, sem mudar de janela, atravessa da esquerda.
    /// </summary>
    public void Pour(int windows, double level)
    {
        windows = Math.Clamp(windows, 0, Windows);
        level = Math.Clamp(double.IsFinite(level) ? level : 0, 0, 1);
        if (windows == Filled && level == Level) return;
        // O tempo passando sobe um fio de cada vez: a superfície acompanha sem levantar onda.
        bool seep = windows == Filled && Math.Abs(level - Level) < Tz.Water.Seep;
        int from = Filled * Nodes, to = windows * Nodes;
        for (int i = 0; i < _next.Length; i++)
        {
            double next = i < to ? level : 0;
            if (next == _next[i]) continue;
            _next[i] = next;
            // Uma frente que ainda não chegou continua no caminho dela e só leva a altura nova.
            if (seep) { if (_wait[i] <= 0) _aim[i] = next; continue; }
            double run = to > from ? i - from : to < from ? from - 1 - i : i;
            _wait[i] = Math.Max(0, run) / Nodes / Tz.Water.Front;
        }
        _wet = Math.Max(Wet, windows);
        Filled = windows;
        Level = level;
        Moving = true;
    }

    /// <summary>Uma gota ou um gole caindo em <paramref name="at"/> (0 a 1 da largura): afunda ali e levanta em volta.</summary>
    public void Splash(double at, double strength)
    {
        int n = Wet * Nodes;      // janela seca não respinga
        if (n == 0) return;
        double center = Math.Clamp(at, 0, 1) * (n - 1), width = Math.Max(1, n * .17), dip = 0, around = 0;
        for (int i = 0; i < n; i++)
        {
            double d = (i - center) / width, bell = Math.Exp(-d * d);
            dip += (1 - 2 * d * d) * bell;
            around += bell;
        }
        for (int i = 0; i < n; i++)
        {
            // O que afunda no meio levanta no anel; perto da parede o anel é cortado e a sobra volta para a própria gota.
            double d = (i - center) / width, bell = Math.Exp(-d * d);
            _flow[i] -= strength * ((1 - 2 * d * d) - dip / around) * bell;
        }
        Moving = true;
    }

    /// <summary>Liga ou acalma o mar de fundo; ele cresce e some devagar.</summary>
    public void Tide(bool on)
    {
        double to = on ? 1 : 0;
        if (to == _swellTo) return;
        _swellTo = to;
        Moving = true;
    }

    /// <summary>Resolve tudo na hora: superfície lisa na altura pedida.</summary>
    public void Settle()
    {
        for (int i = 0; i < _level.Length; i++)
        {
            _level[i] = _aim[i] = _next[i] = i < Filled * Nodes ? Level : 0;
            _speed[i] = _wait[i] = _wave[i] = _flow[i] = 0;
        }
        _swell = _swellTo;
        _wet = Filled;
        _left = 0;
        Moving = false;
    }

    /// <summary>Anda o tempo. Devolve true enquanto houver água em movimento, sem contar o mar de fundo já formado.</summary>
    public bool Step(double dt)
    {
        dt = double.IsFinite(dt) ? Math.Clamp(dt, 0, .25) : 0;
        _time = (_time + dt) % Tz.Water.Loop;
        if (!Moving) return false;
        _left += dt;
        while (_left >= Tick)
        {
            _left -= Tick;
            Advance();
        }
        _swell += Math.Clamp(_swellTo - _swell, -dt / Tz.Water.Calm, dt / Tz.Water.Calm);
        if (!Still()) return true;
        Settle();
        return false;
    }

    void Advance()
    {
        const double w = Tz.Water.Rise;
        int n = _level.Length, wet = Wet * Nodes;
        for (int i = 0; i < n; i++)
        {
            if (_wait[i] > 0) _wait[i] -= Tick;
            if (_wait[i] <= 0) _aim[i] = _next[i];
            _speed[i] += (w * w * (_aim[i] - _level[i]) - 2 * w * _speed[i]) * Tick;
            _level[i] += _speed[i] * Tick;
        }
        // O que sai de um ponto entra no vizinho, e nada passa das paredes: a ondulação nunca cria nem some com água.
        double stiff = _pace * Nodes * _pace * Nodes, push = Tz.Water.Push * _pace / Tz.Water.Wave * Nodes * Nodes;
        _flux[0] = _flux[wet] = 0;
        for (int i = 1; i < wet; i++) _flux[i] = stiff * (_wave[i - 1] - _wave[i]) + push * (_speed[i - 1] - _speed[i]);
        for (int i = 0; i < wet; i++) _flow[i] += (_flux[i] - _flux[i + 1] - Tz.Water.Drag * _flow[i]) * Tick;
        for (int i = 0; i < wet; i++) _wave[i] += _flow[i] * Tick;
    }

    bool Still()
    {
        if (_swell != _swellTo) return false;
        for (int i = 0; i < _level.Length; i++)
            if (_wait[i] > 0 || Math.Abs(_level[i] - _next[i]) > .003 || Math.Abs(_wave[i]) > .004
                || Math.Abs(_speed[i]) > .03 || Math.Abs(_flow[i]) > .05) return false;
        return true;
    }

    /// <summary>Altura da água no ponto <paramref name="node"/> da janela. <paramref name="back"/> pede a onda de trás.</summary>
    public double Height(int window, int node, bool back = false)
    {
        int i = window * Nodes + node;
        double level = _level[i], wave = _wave[i];
        if (back)
        {
            // A onda de trás é a mesma água um pouco adiante, por isso as duas se cruzam em vez de andar coladas.
            int last = Math.Max(i, Wet * Nodes - 1), near = i + Nodes / 2;
            wave = -.6 * _wave[near <= last ? near : Math.Max(0, 2 * last - near)];     // na parede ela volta, como a da frente
        }
        double x = window + node / (double)(Nodes - 1), turn = Math.Tau * _time / Tz.Water.Loop;
        double tide = back
            ? Math.Sin(Math.Tau * x / 2.9 + 5 * turn + 1.9) + .35 * Math.Sin(Math.Tau * x / 1.3 - 7 * turn)
            : Math.Sin(Math.Tau * x / 3.4 - 6 * turn) + .4 * Math.Sin(Math.Tau * x / 1.6 + 5 * turn + .8);
        // Água rasa quase não ondula; janela seca, nada.
        double depth = Math.Clamp(level / Tz.Water.Shallow, 0, 1);
        return Math.Clamp(level + depth * (wave + _swell * Tz.Water.Tide * tide), 0, 1);
    }
}
