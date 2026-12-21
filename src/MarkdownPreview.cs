using System.Text;
using System.Text.RegularExpressions;

namespace AudioNotes;

internal sealed class MarkdownPreview : RichTextBox
{
    private static readonly Regex Heading = new(@"^ {0,3}(#{1,6})[ \t]+(.*)$");
    private static readonly Regex Bullet = new(@"^ {0,3}[-+*][ \t]+(.*)$");
    private static readonly Regex Inline = new(
        @"\\(?<literal>[\\`*_])|`(?<code>[^`]+)`|\*\*\*(?<both>[^*]+)\*\*\*|___(?<both>[^_]+)___|\*\*(?<bold>[^*]+)\*\*|__(?<bold>[^_]+)__|\*(?<italic>[^*]+)\*|_(?<italic>[^_]+)_",
        RegexOptions.NonBacktracking);

    private readonly List<(int Start, int Length, AudioClip Clip)> _audioLinks = [];

    public event Action<AudioClip>? AudioClicked;
    public AudioClip? AudioAtCaret => AudioAt(SelectionStart);

    public MarkdownPreview()
    {
        ReadOnly = true;
        BorderStyle = BorderStyle.None;
        DetectUrls = false;
    }

    public void Render(string markdown, Color accent, Color muted, IReadOnlyList<AudioClip> clips)
    {
        _audioLinks.Clear();
        Cursor = Cursors.IBeam;
        var text = new StringBuilder();
        var styles = new List<(int Start, int Length, float Size, FontStyle FontStyle, Color Color, bool Code)>();
        var fenceLength = 0;
        var firstLine = true;

        foreach (var sourceLine in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            if (MarkdownAudio.UpdateFence(sourceLine, ref fenceLength)) continue;

            if (!firstLine) text.Append('\n');
            firstLine = false;
            if (fenceLength != 0)
            {
                Append(sourceLine.AsSpan(), Font.Size, FontStyle.Regular, accent, code: true);
                continue;
            }

            if (MarkdownAudio.FindClip(sourceLine, clips) is { } clip)
            {
                var label = $"\u25b6  {clip.Name.ReplaceLineEndings(" ")}  ·  Слушать / остановить";
                _audioLinks.Add((text.Length, label.Length, clip));
                Append(label, Font.Size, FontStyle.Underline, accent);
                continue;
            }

            var line = sourceLine;
            var trimmed = line.TrimStart(' ');
            var size = Font.Size;
            var style = FontStyle.Regular;
            var color = ForeColor;
            var heading = Heading.Match(line);
            var bullet = Bullet.Match(line);
            if (heading.Success)
            {
                line = heading.Groups[2].Value;
                size += (7 - heading.Groups[1].Length) * 2;
                style = FontStyle.Bold;
                color = accent;
            }
            else if (bullet.Success)
            {
                text.Append("\u2022  ");
                line = bullet.Groups[1].Value;
            }
            else if (trimmed.StartsWith('>') && sourceLine.Length - trimmed.Length <= 3)
            {
                line = "\u2502  " + trimmed[1..].TrimStart(' ');
                color = muted;
            }

            var start = 0;
            foreach (Match match in Inline.Matches(line))
            {
                Append(line.AsSpan(start, match.Index - start), size, style, color);
                if (match.Groups["literal"].Success)
                    Append(match.Groups["literal"].ValueSpan, size, style, color);
                else if (match.Groups["code"].Success)
                    Append(match.Groups["code"].ValueSpan, size, style, accent, code: true);
                else if (match.Groups["both"].Success)
                    Append(match.Groups["both"].ValueSpan, size, style | FontStyle.Bold | FontStyle.Italic, color);
                else if (match.Groups["bold"].Success)
                    Append(match.Groups["bold"].ValueSpan, size, style | FontStyle.Bold, color);
                else
                    Append(match.Groups["italic"].ValueSpan, size, style | FontStyle.Italic, color);
                start = match.Index + match.Length;
            }
            Append(line.AsSpan(start), size, style, color);
        }

        if (string.IsNullOrWhiteSpace(markdown))
        {
            text.Clear();
            Append("Нет текста", Font.Size, FontStyle.Regular, muted);
        }

        Text = text.ToString();
        SelectAll();
        SelectionFont = Font;
        SelectionColor = ForeColor;
        foreach (var run in styles)
        {
            Select(run.Start, run.Length);
            using var font = new Font(run.Code ? "Consolas" : Font.Name, run.Size, run.FontStyle);
            SelectionFont = font;
            SelectionColor = run.Color;
        }
        Select(0, 0);
        ScrollToCaret();

        void Append(ReadOnlySpan<char> value, float size, FontStyle style, Color color, bool code = false)
        {
            if (value.IsEmpty) return;
            if (code || size != Font.Size || style != FontStyle.Regular || color != ForeColor)
                styles.Add((text.Length, value.Length, size, style, color, code));
            text.Append(value);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = AudioAtPoint(e.Location) != null ? Cursors.Hand : Cursors.IBeam;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && SelectionLength == 0 && AudioAtPoint(e.Location) is { } clip)
            AudioClicked?.Invoke(clip);
    }

    private AudioClip? AudioAtPoint(Point point)
    {
        if (_audioLinks.Count == 0) return null;
        var index = GetCharIndexFromPosition(point);
        var clip = AudioAt(index);
        if (clip == null) return null;
        var start = GetPositionFromCharIndex(index);
        var end = GetPositionFromCharIndex(index + 1);
        if (point.Y < start.Y || point.Y >= start.Y + Font.Height) return null;
        return end.Y == start.Y && point.X > end.X ? null : clip;
    }

    private AudioClip? AudioAt(int index)
    {
        foreach (var link in _audioLinks)
            if (index >= link.Start && index < link.Start + link.Length) return link.Clip;
        return null;
    }
}
