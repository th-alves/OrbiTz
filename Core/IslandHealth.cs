using System.Windows;

namespace TzOrbity;

/// <summary>
/// Respostas para "a ilha não aparece". A posição já é encaixada na tela (<see cref="Placement"/>), então o que
/// sobra são causas que ninguém adivinha de fora: tamanho degenerado salvo, posição fora de todos os monitores,
/// janela oculta ou escondida por um app em tela cheia. Aqui elas viram uma frase e um veredito de conserto —
/// é o que alimenta o Diagnóstico e o aviso de abertura.
///
/// **Opacidade não entra**: o desenho limita o vidro a 1% (`Math.Clamp(S.Opacity, 0.01, 1)`), então ela pesa o
/// tint e nunca apaga a ilha. Tratá-la como defeito sobrescrevia uma escolha legítima do usuário.
/// </summary>
public static class IslandHealth
{
    public enum Cause { None, ZeroSize, OffScreen, Hidden }

    /// <summary>Abaixo disto a forma não desenha nada útil (o mínimo do modo livre recolhido é 140×28).</summary>
    public const double MinSide = 8;

    public readonly record struct Verdict(Cause Cause, string Text)
    {
        public bool Visible => Cause == Cause.None;

        /// <summary>Dá para consertar sem o usuário mexer em nada (posição, tamanho).</summary>
        public bool Fixable => Cause is Cause.ZeroSize or Cause.OffScreen;
    }

    /// <summary>
    /// `left/top/w/h` são da **ilha** em pixels de tela (não da janela, que é maior por causa do halo) e a posição
    /// testada é o centro dela: uma ilha meio para fora ainda aparece, e acusar isso de "sumiu" seria alarme falso.
    /// </summary>
    public static Verdict Check(double left, double top, double w, double h,
        bool windowVisible, bool fullscreenHidden, IReadOnlyList<Int32Rect> screens)
    {
        if (w < MinSide || h < MinSide) return new Verdict(Cause.ZeroSize, $"tamanho degenerado ({w:0}×{h:0})");
        // Lista vazia é falha da consulta de monitores, não ilha fora da tela: não vale acusar nem "consertar".
        if (screens.Count > 0 && !Placement.OnAnyScreen(screens, left + w / 2, top + h / 2))
            return new Verdict(Cause.OffScreen, $"fora de todos os monitores ({left:0},{top:0})");
        if (!windowVisible)
            return new Verdict(Cause.Hidden, fullscreenHidden
                ? "escondida por um app em tela cheia em primeiro plano"
                : "a janela está oculta");
        return new Verdict(Cause.None, "visível");
    }
}
