namespace AudioNotes;

internal static class MarkdownAudio
{
    private static string Marker(AudioClip clip) => $"[audio:{clip.FileName}]";

    public static AudioClip? FindClip(string line, IReadOnlyList<AudioClip> clips)
    {
        var marker = line.Trim();
        if (!marker.StartsWith("[audio:", StringComparison.Ordinal) || !marker.EndsWith(']')) return null;
        var fileName = marker[7..^1];
        return clips.FirstOrDefault(clip => clip.FileName == fileName);
    }

    public static string Place(string text, int position, AudioClip clip)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').ToList();
        var index = position == text.Length ? lines.Count : text[..position].ReplaceLineEndings("\n").Count(c => c == '\n');
        var marker = Marker(clip);
        var fence = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            if (i == index && fence != 0) index++;
            if (UpdateFence(lines[i], ref fence) || fence != 0 || lines[i].Trim() != marker) continue;
            lines.RemoveAt(i);
            if (i < index) index--;
            i--;
        }
        if (fence != 0 && index == lines.Count) return text; // An open code block extends to the end of the note.
        if (lines.Count == 1 && lines[0].Length == 0) return marker;
        lines.Insert(index, marker);
        return string.Join(Environment.NewLine, lines);
    }

    public static string Remove(string text, AudioClip clip)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var marker = Marker(clip);
        var fence = 0;
        var kept = lines.Where(line => UpdateFence(line, ref fence) || fence != 0 || line.Trim() != marker).ToArray();
        return kept.Length == lines.Length ? text : string.Join(Environment.NewLine, kept);
    }

    public static bool UpdateFence(string line, ref int fence)
    {
        var trimmed = line.TrimStart(' ');
        var ticks = trimmed.Length - trimmed.TrimStart('`').Length;
        if (line.Length - trimmed.Length > 3 || ticks < 3) return false;
        var rest = trimmed[ticks..];
        if (fence == 0 && !rest.Contains('`'))
        {
            fence = ticks;
            return true;
        }
        if (fence == 0 || ticks < fence || !string.IsNullOrWhiteSpace(rest)) return false;
        fence = 0;
        return true;
    }
}
