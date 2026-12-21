namespace AudioNotes;

internal sealed partial class MainForm
{
    private const string ClipDragFormat = "AudioNotes.AudioClip";
    private AudioClip? _dragCandidate;
    private AudioClip? _draggedClip;
    private Rectangle _dragStart;
    private int _clipDropIndex = -1;

    private void ConfigureAudioDrag()
    {
        _clips.AllowDrop = true;
        _clips.MouseDown += (_, e) =>
        {
            var index = _clips.IndexFromPoint(e.Location);
            _dragCandidate = e.Button == MouseButtons.Left && index >= 0 ? (AudioClip)_clips.Items[index] : null;
            var size = SystemInformation.DragSize;
            _dragStart = new Rectangle(e.X - size.Width / 2, e.Y - size.Height / 2, size.Width, size.Height);
        };
        _clips.MouseUp += (_, _) => _dragCandidate = null;
        _clips.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _dragCandidate is not { } clip || _dragStart.Contains(e.Location) || _audio.IsRecording) return;
            _dragCandidate = null;
            _draggedClip = clip;
            try
            {
                var data = new DataObject();
                data.SetData(ClipDragFormat, false, clip.FileName);
                _clips.DoDragDrop(data, DragDropEffects.Move);
            }
            finally
            {
                _draggedClip = null;
                SetClipDropIndex(-1);
            }
        };
        _clips.DragEnter += UpdateClipDrop;
        _clips.DragOver += UpdateClipDrop;
        _clips.DragLeave += (_, _) => SetClipDropIndex(-1);
        _clips.DragDrop += DropOnClipList;
        foreach (Control target in _writingArea.Controls)
        {
            target.AllowDrop = true;
            target.DragEnter += UpdateTextDrop;
            target.DragOver += UpdateTextDrop;
            target.DragDrop += DropOnText;
        }
    }

    private bool CanDropClip(DragEventArgs e) => !_audio.IsRecording && _draggedClip is { } clip
        && _active?.Clips.Contains(clip) == true && e.Data?.GetDataPresent(ClipDragFormat, false) == true;

    private void UpdateClipDrop(object? sender, DragEventArgs e)
    {
        var allowed = CanDropClip(e);
        e.Effect = allowed ? DragDropEffects.Move : DragDropEffects.None;
        SetClipDropIndex(allowed ? GetClipDropIndex(e) : -1);
    }

    private void UpdateTextDrop(object? sender, DragEventArgs e) =>
        e.Effect = _editing && CanDropClip(e) ? DragDropEffects.Move : DragDropEffects.None;

    private int GetClipDropIndex(DragEventArgs e)
    {
        var point = _clips.PointToClient(new Point(e.X, e.Y));
        var index = _clips.IndexFromPoint(point);
        if (index < 0) return _clips.Items.Count;
        var row = _clips.GetItemRectangle(index);
        return point.Y < row.Top + row.Height / 2 ? index : index + 1;
    }

    private void SetClipDropIndex(int index)
    {
        if (_clipDropIndex == index) return;
        _clipDropIndex = index;
        _clips.Invalidate();
    }

    private void DropOnClipList(object? sender, DragEventArgs e)
    {
        if (!CanDropClip(e) || _active is not { } note || _draggedClip is not { } clip) return;
        var from = note.Clips.IndexOf(clip);
        var to = GetClipDropIndex(e);
        if (from < to) to--;
        SetClipDropIndex(-1);
        if (from == to) return;
        note.Clips.RemoveAt(from);
        note.Clips.Insert(to, clip);
        TouchNote();
        RefreshClips(clip);
    }

    private void DropOnText(object? sender, DragEventArgs e)
    {
        if (!_editing || !CanDropClip(e) || _draggedClip is not { } clip) return;
        var point = _text.PointToClient(new Point(e.X, e.Y));
        var source = _text.Text;
        var position = _text.GetCharIndexFromPosition(point);
        if (point.Y >= _text.GetPositionFromCharIndex(position).Y + _text.Font.Height / 2)
        {
            var endOfLine = source.IndexOf('\n', position);
            position = endOfLine < 0 ? source.Length : endOfLine + 1;
        }
        var updated = MarkdownAudio.Place(source, position, clip);
        if (source != updated) _text.Text = updated;
        _text.Focus();
    }
}
