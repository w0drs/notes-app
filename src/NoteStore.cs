using System.Text.Json;
using System.Text.Json.Serialization;

namespace AudioNotes;

internal sealed class Note
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public List<AudioClip> Clips { get; set; } = [];

    [JsonIgnore]
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Без названия" : Title.Trim();
}

internal sealed record AudioClip(string Name, string FileName);

internal sealed class NoteStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _notesFile;
    private readonly string _audioFolder;

    public NoteStore(string folder)
    {
        _notesFile = Path.Combine(folder, "notes.json");
        _audioFolder = Path.Combine(folder, "audio");
        Directory.CreateDirectory(_audioFolder);
    }

    public List<Note> Load()
    {
        if (!File.Exists(_notesFile)) return [];
        return JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(_notesFile))
            ?? throw new JsonException("Ожидался список заметок.");
    }

    public void Save(List<Note> notes)
    {
        var tempFile = _notesFile + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(notes, JsonOptions));
        File.Move(tempFile, _notesFile, overwrite: true);
    }

    public string AudioPath(AudioClip clip) => Path.Combine(_audioFolder, Path.GetFileName(clip.FileName));

    public AudioClip NewClip(string name, string extension) => new(name, $"{Guid.NewGuid():N}{extension}");
}
