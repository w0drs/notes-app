using System.Runtime.InteropServices;
using System.Text;

namespace AudioNotes;

// WinMM keeps the app dependency-free. Recordings are uncompressed mono PCM WAV.
internal sealed class AudioService : IDisposable
{
    public bool IsRecording { get; private set; }
    public bool IsPlaying => _playbackOpen && Send("status notes_player mode") == "playing";
    private bool _playbackOpen;
    private string? _playbackTemp;

    public void StartRecording()
    {
        StopPlayback();
        Send("open new type waveaudio alias notes_recorder");
        try
        {
            Send("set notes_recorder time format milliseconds");
            Send("set notes_recorder format tag pcm channels 1 samplespersec 16000 bitspersample 16 alignment 2 bytespersec 32000");
            Send("record notes_recorder");
            IsRecording = true;
        }
        catch
        {
            Close("notes_recorder");
            throw;
        }
    }

    public void SaveRecording(string path)
    {
        if (!IsRecording) return;
        string? temp = null;
        try
        {
            try
            {
                Send("stop notes_recorder wait");
                temp = TempPathIfNeeded(path);
                Send($"save notes_recorder \"{temp ?? path}\" wait");
            }
            finally
            {
                Close("notes_recorder");
                IsRecording = false;
            }
            if (temp != null) File.Move(temp, path);
        }
        finally { CleanTemp(temp); }
    }

    public void Play(string path)
    {
        StopPlayback();
        try
        {
            OpenAudio(path, "notes_player", out _playbackTemp);
            _playbackOpen = true;
            Send("play notes_player");
        }
        catch
        {
            StopPlayback();
            throw;
        }
    }

    public void CheckFile(string path)
    {
        string? temp = null;
        try
        {
            OpenAudio(path, "notes_probe", out temp);
            try
            {
                if (!long.TryParse(Send("status notes_probe length"), out var length) || length <= 0)
                    throw new IOException("В файле нет звука или его формат не поддерживается.");
            }
            finally { Close("notes_probe"); }
        }
        finally { CleanTemp(temp); }
    }

    private static void OpenAudio(string path, string alias, out string? temp)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Аудиофайл не найден.", path);
        var type = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".wav" => "waveaudio",
            ".mp3" => "mpegvideo",
            _ => throw new IOException("Поддерживаются только файлы WAV и MP3.")
        };
        temp = TempPathIfNeeded(path);
        if (temp != null) File.Copy(path, temp);
        Send($"open \"{temp ?? path}\" type {type} alias {alias} wait");
    }

    // WinMM's legacy WAV driver rejects paths of 128 characters or more.
    private static string? TempPathIfNeeded(string path) => path.Length < 128 && !path.Contains('!') ? null
        : Path.Combine(Path.GetTempPath(), $"an-{Guid.NewGuid():N}"[..15] + Path.GetExtension(path));

    private static void CleanTemp(string? path)
    {
        if (path == null) return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void StopPlayback()
    {
        if (_playbackOpen) Close("notes_player");
        _playbackOpen = false;
        CleanTemp(_playbackTemp);
        _playbackTemp = null;
    }

    public void Dispose()
    {
        StopPlayback();
        if (IsRecording) Close("notes_recorder");
        IsRecording = false;
    }

    private static void Close(string alias) => MciSendString($"close {alias} wait", null, 0, IntPtr.Zero);

    private static string Send(string command)
    {
        var buffer = new StringBuilder(256);
        CheckError(MciSendString(command, buffer, buffer.Capacity, IntPtr.Zero));
        return buffer.ToString();
    }

    private static void CheckError(uint error)
    {
        if (error == 0) return;
        var buffer = new StringBuilder(256);
        var message = MciGetErrorString(error, buffer, buffer.Capacity) ? buffer.ToString() : $"MCI: {error}";
        throw new IOException(message);
    }

    [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MciSendString(string command, StringBuilder? result, int length, IntPtr callback);

    [DllImport("winmm.dll", EntryPoint = "mciGetErrorStringW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MciGetErrorString(uint error, StringBuilder result, int length);
}
