using System.Runtime.InteropServices;

namespace Oversaper.View;

/// <summary>
/// Короткие простые звуки «как в старых играх»: щелчок, взрыв, сигнал.
/// Синтезируются кодом в WAV во временной папке — без внешних файлов.
/// Через winmm.PlaySound (Windows); при недоступности игра просто молчит.
/// </summary>
internal sealed class SoundFx
{
    private const int Rate = 22050;
    private readonly Dictionary<string, byte[]> _raw = new();
    private readonly Dictionary<string, string> _files = new();
    private float _volume = 1f;

    /// <summary>Общий выключатель коротких звуков (настройки в меню).</summary>
    public bool Enabled = true;

    [DllImport("winmm.dll", SetLastError = true)]
    private static extern bool PlaySound(string? fileName, IntPtr module, int flags);

    private const int SNDAsync = 0x1, SndFilename = 0x20000, SndNoDefault = 0x2;

    public SoundFx()
    {
        try
        {
            _raw["click"] = Beep(900, 0.03, 0.4, square: true);
            _raw["open"] = Sweep(500, 850, 0.05, 0.4);
            _raw["boom"] = Boom();
            _raw["item"] = Concat(Beep(880, 0.07, 0.5), Beep(1320, 0.07, 0.5));
            _raw["pickup"] = Sweep(660, 1100, 0.09, 0.5);
            _raw["life"] = Sweep(300, 120, 0.25, 0.5);
            _raw["over"] = Concat(
                Beep(330, 0.12, 0.5), Beep(262, 0.12, 0.5), Beep(196, 0.2, 0.5));
            WriteFiles();
        }
        catch
        {
            // без звука игра всё равно работает
        }
    }

    /// <summary>Громкость коротких звуков в процентах (0–100) — пересобирает файлы.</summary>
    public int VolumePercent
    {
        set
        {
            _volume = Math.Clamp(value, 0, 100) / 100f;
            try { WriteFiles(); }
            catch { /* не критично */ }
        }
    }

    public void Play(string name)
    {
        if (!Enabled || _volume <= 0f) return;
        if (!_files.TryGetValue(name, out var path)) return;
        try { PlaySound(path, IntPtr.Zero, SNDAsync | SndFilename | SndNoDefault); }
        catch { /* проигнорировали — не критично */ }
    }

    /// <summary>Записывает все звуки во временные файлы с текущей громкостью.</summary>
    private void WriteFiles()
    {
        foreach (var (name, pcm) in _raw)
            _files[name] = WriteWav(pcm, _volume);
    }

    private static string WriteWav(byte[] pcm, float scale)
    {
        // 8-битный PCM беззнаковый: тишина — 128, масштабируем амплитуду вокруг неё
        var data = new byte[pcm.Length];
        for (int i = 0; i < pcm.Length; i++)
            data[i] = (byte)Math.Clamp(128 + (pcm[i] - 128) * scale, 0, 255);

        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{Guid.NewGuid():N}.wav");
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8);
        w.Write(36 + data.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);          // PCM
        w.Write((short)1);          // моно
        w.Write(Rate);
        w.Write(Rate);              // байт/сек
        w.Write((short)1);          // выравнивание
        w.Write((short)8);          // бит на сэмпл
        w.Write("data"u8);
        w.Write(data.Length);
        w.Write(data);
        return path;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        int offset = 0;
        foreach (var p in parts)
        {
            p.CopyTo(result, offset);
            offset += p.Length;
        }
        return result;
    }

    private static byte[] Beep(double freq, double sec, double vol, bool square = false)
    {
        int n = (int)(Rate * sec);
        var buf = new byte[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double s = Math.Sin(2 * Math.PI * freq * t);
            if (square) s = Math.Sign(s) * 0.7;
            double env = 1 - i / (double)n; // короткое затухание
            buf[i] = (byte)(128 + (int)(s * vol * env * 110));
        }
        return buf;
    }

    private static byte[] Sweep(double f0, double f1, double sec, double vol)
    {
        int n = (int)(Rate * sec);
        var buf = new byte[n];
        for (int i = 0; i < n; i++)
        {
            double p = i / (double)n;
            double t = i / (double)Rate;
            double f = f0 + (f1 - f0) * p;
            double s = Math.Sin(2 * Math.PI * f * t);
            buf[i] = (byte)(128 + (int)(s * vol * (1 - p) * 110));
        }
        return buf;
    }

    private static byte[] Boom()
    {
        double sec = 0.4;
        int n = (int)(Rate * sec);
        var buf = new byte[n];
        var rnd = new Random(42);
        for (int i = 0; i < n; i++)
        {
            double p = i / (double)n;
            double noise = (rnd.NextDouble() * 2 - 1) * 0.6;
            double sine = Math.Sin(2 * Math.PI * (80 - 50 * p) * (i / (double)Rate)) * 0.5;
            double env = Math.Pow(1 - p, 2.2);
            buf[i] = (byte)(128 + (int)((noise + sine) * env * 110));
        }
        return buf;
    }
}
