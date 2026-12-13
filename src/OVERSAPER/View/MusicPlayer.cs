using System.Runtime.InteropServices;
using System.Text;

namespace Oversaper.View;

/// <summary>
/// Фоновая музыка: два трека (меню/игра и экран смерти), встроенные в сборку.
/// Проигрывается через winmm MCI (mp3), зацикливается; при недоступности
/// кодека или API — тихо молчит, игра работает без музыки.
/// </summary>
internal sealed class MusicPlayer
{
    public enum Track { None, Menu, Death }

    private const string Alias = "oversaper_music";

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? ret, int retLen, IntPtr flags);

    private static readonly Dictionary<Track, string> TempFiles = new();

    private Track _current;
    private bool _enabled = true;
    private int _volumePercent = 100;

    /// <summary>Общий выключатель музыки: false — останавливает текущий трек.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (!value) Stop();
        }
    }

    /// <summary>Громкость музыки в процентах (0–100), применяется и на лету.</summary>
    public int VolumePercent
    {
        get => _volumePercent;
        set
        {
            _volumePercent = Math.Clamp(value, 0, 100);
            if (_current != Track.None) SendVolume();
        }
    }

    private void SendVolume() => Send($"setaudio {Alias} volume to {_volumePercent * 10}");

    /// <summary>Играть трек по кругу. Повторный вызов с тем же треком — ничего не делает.</summary>
    public void Play(Track track)
    {
        if (!_enabled || track == Track.None) return;
        if (_current == track) return;
        Stop();
        var path = Extract(track);
        if (path is null) return;
        if (Send($"open \"{path}\" type mpegvideo alias {Alias}") != 0) return;
        SendVolume(); // громкость задаётся после открытия устройства MCI
        if (Send($"play {Alias} repeat") != 0)
        {
            Stop();
            return;
        }
        _current = track;
    }

    public void Stop()
    {
        _current = Track.None;
        Send($"close {Alias}");
    }

    /// <summary>Распаковывает встроенный mp3 во временную папку (MCI играет только из файла).</summary>
    private static string? Extract(Track track)
    {
        if (TempFiles.TryGetValue(track, out var p) && File.Exists(p)) return p;
        var asm = typeof(MusicPlayer).Assembly;
        var suffix = track == Track.Menu ? "music_menu.mp3" : "music_death.mp3";
        var name = Array.Find(asm.GetManifestResourceNames(), n => n.EndsWith(suffix));
        if (name is null) return null;
        using var s = asm.GetManifestResourceStream(name);
        if (s is null) return null;
        string path = Path.Combine(Path.GetTempPath(), $"oversaper_{suffix}");
        try
        {
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            s.CopyTo(fs);
        }
        catch
        {
            return null; // временная папка недоступна — без музыки
        }
        TempFiles[track] = path;
        return path;
    }

    private static int Send(string command)
    {
        try { return mciSendString(command, null, 0, IntPtr.Zero); }
        catch { return -1; }
    }
}
