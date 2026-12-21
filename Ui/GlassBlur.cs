using System.Buffers;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TzIsland;

/// <summary>
/// Desfoque de caixa em CPU pura (três passadas ≈ gaussiana): roda em qualquer thread, sem efeito do WPF, e o custo
/// não depende do raio (somas correntes, O(pixels) por passada). Os vetores de trabalho vêm do ArrayPool: a
/// recaptura de 500 ms do vidro não gera mais ~2 MB/s de lixo no LOH.
/// </summary>
public static class GlassBlur
{
    /// <summary>
    /// Desfoca as primeiras <paramref name="rows"/> linhas de <paramref name="src"/> e devolve um bitmap congelado
    /// desse recorte. O raio é o do <c>BlurEffect</c> do WPF (tratado como 3σ).
    /// </summary>
    public static BitmapSource BoxBlur(BitmapSource src, double radius, int rows, double saturation = 1)
        => BoxBlur(src, radius, rows, saturation, out _);

    /// <summary>
    /// Igual ao <see cref="BoxBlur(BitmapSource, double, int, double)"/> e devolve também a luminância média
    /// (0..1) do resultado, usada pelo vidro para adaptar o peso do tint ao que está atrás dele.
    /// </summary>
    public static BitmapSource BoxBlur(BitmapSource src, double radius, int rows, double saturation, out double luminance)
    {
        int w = src.PixelWidth, h = Math.Clamp(rows, 1, src.PixelHeight), stride = w * 4;
        BitmapSource bgr = src.Format == PixelFormats.Bgr32 || src.Format == PixelFormats.Bgra32
            ? src
            : new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
        byte[]? source = null, work = null;
        try
        {
            source = ArrayPool<byte>.Shared.Rent(stride * h);
            bgr.CopyPixels(new Int32Rect(0, 0, w, h), source, stride, 0);
            // Raio grande não deixa detalhe que justifique a resolução: reduz por média de blocos s×s e desfoca com raio/s.
            // O bitmap volta menor e o Image (Stretch=Fill) o estica de graça na composição.
            int s = radius >= 48 ? 4 : radius >= 16 ? 2 : 1;
            while (s > 1 && (w / s < 16 || h / s < 8)) s /= 2;
            int outW = w, outH = h;
            double outRadius = radius;
            work = source;
            if (s > 1)
            {
                int sw = w / s, sh = h / s;
                work = ArrayPool<byte>.Shared.Rent(sw * sh * 4);
                Shrink(source, work, w, sh, s);
                outW = sw; outH = sh; outRadius = radius / s;
            }
            if (outRadius >= 0.5) Blur(work, outW, outH, outRadius);
            if (saturation != 1) Saturate(work, outW, outH, saturation);
            luminance = MeanLuminance(work, outW, outH);
            var done = BitmapSource.Create(outW, outH, 96, 96, PixelFormats.Bgr32, null, work, outW * 4);
            done.Freeze();
            return done;
        }
        finally
        {
            if (source != null) ArrayPool<byte>.Shared.Return(source);
            if (work != null && !ReferenceEquals(work, source)) ArrayPool<byte>.Shared.Return(work);
        }
    }

    static double MeanLuminance(byte[] px, int w, int h)
    {
        long sum = 0;
        int n = w * h * 4;
        for (int i = 0; i < n; i += 4)
            sum += (px[i + 2] * 77 + px[i + 1] * 150 + px[i] * 29) >> 8;   // Bgr32: 0=B, 1=G, 2=R
        return w * h > 0 ? sum / (double)(w * h) / 255.0 : 0;
    }

    /// <summary>
    /// Realce de cor do Liquid Glass: afasta cada canal do cinza de mesmo brilho, sem mudar a luminância.
    /// Ponto fixo (saturação × 256) para não alocar nem usar ponto flutuante no laço de pixels.
    /// </summary>
    static void Saturate(byte[] px, int w, int h, double saturation)
    {
        int s = (int)Math.Round(saturation * 256), n = w * h * 4;
        for (int i = 0; i < n; i += 4)
        {
            int b = px[i], g = px[i + 1], r = px[i + 2];
            int l = (r * 77 + g * 150 + b * 29) >> 8;
            px[i] = (byte)Math.Clamp(l + (((b - l) * s) >> 8), 0, 255);
            px[i + 1] = (byte)Math.Clamp(l + (((g - l) * s) >> 8), 0, 255);
            px[i + 2] = (byte)Math.Clamp(l + (((r - l) * s) >> 8), 0, 255);
        }
    }

    static void Shrink(byte[] px, byte[] o, int w, int outH, int s)
    {
        int sw = w / s, stride = w * 4, n = s * s;
        var acc = ArrayPool<int>.Shared.Rent(sw * 3);
        try
        {
            for (int y = 0; y < outH; y++)
            {
                Array.Clear(acc, 0, sw * 3);
                for (int dy = 0; dy < s; dy++)
                {
                    int row = (y * s + dy) * stride;
                    for (int x = 0; x < sw; x++)
                    {
                        int p = row + x * s * 4, a = x * 3;
                        for (int dx = 0; dx < s; dx++, p += 4) { acc[a] += px[p]; acc[a + 1] += px[p + 1]; acc[a + 2] += px[p + 2]; }
                    }
                }
                int orow = y * sw * 4;
                for (int x = 0; x < sw; x++)
                {
                    int q = orow + x * 4, a = x * 3;
                    o[q] = (byte)(acc[a] / n); o[q + 1] = (byte)(acc[a + 1] / n); o[q + 2] = (byte)(acc[a + 2] / n); o[q + 3] = 255;
                }
            }
        }
        finally { ArrayPool<int>.Shared.Return(acc); }
    }

    static void Blur(byte[] px, int w, int h, double radius)
    {
        int len = w * h * 4;
        var tmp = ArrayPool<byte>.Shared.Rent(len);   // reaproveitado pelas três passadas
        try
        {
            foreach (int size in BoxesForGauss(radius / 3.0, 3))
            {
                int r = (size - 1) / 2;
                if (r < 1) continue;
                BoxH(px, tmp, w, h, r);
                BoxV(tmp, px, w, h, r);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(tmp); }
    }

    /// <summary>Tamanhos de caixa que aproximam uma gaussiana de sigma em n passadas (fórmula de Ivan Kutskir).</summary>
    static int[] BoxesForGauss(double sigma, int n)
    {
        double wIdeal = Math.Sqrt(12 * sigma * sigma / n + 1);
        int wl = (int)Math.Floor(wIdeal);
        if (wl % 2 == 0) wl--;
        int wu = wl + 2;
        double m = Math.Round((12 * sigma * sigma - n * wl * wl - 4 * n * wl - 3 * n) / (-4.0 * wl - 4));
        var sizes = new int[n];
        for (int i = 0; i < n; i++) sizes[i] = i < m ? wl : wu;
        return sizes;
    }

    // Divisão trocada por multiplicação em ponto fixo: (soma * inv + 32768) >> 16, com inv = 65536 / (2r + 1).
    static void BoxH(byte[] src, byte[] dst, int w, int h, int r)
    {
        int inv = 65536 / (2 * r + 1), last = w - 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 4;
            int sb = src[row] * (r + 1), sg = src[row + 1] * (r + 1), sr = src[row + 2] * (r + 1);   // borda replicada
            for (int i = 1; i <= r; i++)
            {
                int p = row + Math.Min(i, last) * 4;
                sb += src[p]; sg += src[p + 1]; sr += src[p + 2];
            }
            for (int x = 0; x < w; x++)
            {
                int o = row + x * 4;
                dst[o] = (byte)((sb * inv + 32768) >> 16); dst[o + 1] = (byte)((sg * inv + 32768) >> 16); dst[o + 2] = (byte)((sr * inv + 32768) >> 16); dst[o + 3] = 255;
                int a = row + Math.Min(x + r + 1, last) * 4, d = row + Math.Max(x - r, 0) * 4;
                sb += src[a] - src[d]; sg += src[a + 1] - src[d + 1]; sr += src[a + 2] - src[d + 2];
            }
        }
    }

    // Vertical por LINHAS com um acumulador por coluna: varrer coluna a coluna saltava uma linha inteira de memória a
    // cada pixel e era o grosso do custo.
    static void BoxV(byte[] src, byte[] dst, int w, int h, int r)
    {
        int inv = 65536 / (2 * r + 1), stride = w * 4, n = stride, last = h - 1;
        var acc = ArrayPool<int>.Shared.Rent(n);
        try
        {
            for (int i = 0; i < n; i++) acc[i] = src[i] * (r + 1);
            for (int k = 1; k <= r; k++)
            {
                int row = Math.Min(k, last) * stride;
                for (int i = 0; i < n; i++) acc[i] += src[row + i];
            }
            for (int y = 0; y < h; y++)
            {
                int o = y * stride, a = Math.Min(y + r + 1, last) * stride, d = Math.Max(y - r, 0) * stride;
                for (int i = 0; i < n; i++)
                {
                    dst[o + i] = (byte)((acc[i] * inv + 32768) >> 16);
                    acc[i] += src[a + i] - src[d + i];
                }
                for (int i = 3; i < n; i += 4) dst[o + i] = 255;
            }
        }
        finally { ArrayPool<int>.Shared.Return(acc); }
    }
}
