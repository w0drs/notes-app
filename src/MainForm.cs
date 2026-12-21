using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AudioNotes;

internal sealed partial class MainForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(0x28, 0x28, 0x28);
    private static readonly Color Sidebar = Color.FromArgb(0x21, 0x21, 0x21);
    private static readonly Color Surface = Color.FromArgb(0x32, 0x30, 0x2f);
    private static readonly Color Line = Color.FromArgb(0x50, 0x49, 0x45);
    private static readonly Color Ink = Color.FromArgb(0xeb, 0xdb, 0xb2);
    private static readonly Color Muted = Color.FromArgb(0xbd, 0xae, 0x93);
    private static readonly Color Gold = Color.FromArgb(0xfa, 0xbd, 0x2f);
    private static readonly Color Red = Color.FromArgb(0xfb, 0x49, 0x34);
    private static readonly Color Green = Color.FromArgb(0xb8, 0xbb, 0x26);

    private readonly NoteStore _store;
    private readonly List<Note> _notes;
    private readonly AudioService _audio = new();
    private readonly WhisperService _whisper = new();
    private readonly Stopwatch _recordingTime = new();
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _audioTimer = new() { Interval = 200 };
    private readonly Font _heading = new("Georgia", 24);
    private readonly Font _brand = new("Georgia", 20);
    private readonly Font _body = new("Segoe UI", 11);
    private readonly Font _small = new("Segoe UI", 9);
    private readonly Font _bold = new("Segoe UI Semibold", 11);

    private readonly TextBox _search = new();
    private readonly ListBox _noteList = new();
    private readonly TextBox _title = new();
    private readonly TextBox _text = new NoteTextBox();
    private readonly Panel _writingArea = new();
    private readonly MarkdownPreview _preview = new();
    private readonly Button _editNote = new();
    private readonly ListBox _clips = new();
    private readonly Label _count = new();
    private readonly Label _date = new();
    private readonly Label _saveStatus = new();
    private readonly Label _audioStatus = new();
    private readonly Button _newNote = new();
    private readonly Button _deleteNote = new();
    private readonly Button _record = new();
    private readonly Button _import = new();
    private readonly Button _play = new();
    private readonly Button _deleteClip = new();
    private readonly Button _transcribe = new();
    private readonly TableLayoutPanel _editor = new();
    private readonly Panel _workspace = new();
    private readonly TableLayoutPanel _empty = new();

    private Note? _active;
    private AudioClip? _playing;
    private bool _refreshingList;
    private bool _loadingEditor;
    private bool _editing;
    private bool _dirty;

    public MainForm(NoteStore store)
    {
        _store = store;
        _notes = store.Load();
        Text = "Аудиозаметки";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(1080, 720);
        MinimumSize = new Size(870, 610);
        BackColor = Canvas;
        ForeColor = Ink;
        Font = _body;
        KeyPreview = true;

        var root = Grid(3);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(BuildSidebar(), 0, 0);
        root.Controls.Add(new Panel { BackColor = Line, Dock = DockStyle.Fill, Margin = Padding.Empty }, 1, 0);
        _workspace.Dock = DockStyle.Fill;
        _workspace.Margin = Padding.Empty;
        root.Controls.Add(_workspace, 2, 0);
        BuildEditor();
        BuildEmptyState();

        _search.TextChanged += (_, _) => RefreshNotes();
        _noteList.SelectedIndexChanged += (_, _) =>
        {
            if (!_refreshingList && _noteList.SelectedItem is Note note) ShowNote(note);
        };
        _noteList.MouseClick += (_, e) =>
        {
            var index = _noteList.IndexFromPoint(e.Location);
            if (_editing && e.Button == MouseButtons.Left && index >= 0 && index == _noteList.SelectedIndex)
                SetEditMode(false);
        };
        _title.TextChanged += (_, _) => EditorChanged();
        _text.TextChanged += (_, _) => EditorChanged();
        _clips.SelectedIndexChanged += (_, _) => UpdateAudioControls();
        _clips.DoubleClick += (_, _) => TogglePlayback();
        _preview.AudioClicked += ToggleClipPlayback;
        ConfigureAudioDrag();
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNotes();
            RefreshNotes();
        };
        _audioTimer.Tick += (_, _) => UpdateAudioProgress();
        _audioTimer.Start();
        FormClosing += (_, e) =>
        {
            if (_audio.IsRecording) FinishRecording();
            e.Cancel = !SaveNotes(showError: true);
        };

        ShowNote(_notes.MaxBy(note => note.UpdatedAt));
        RefreshNotes();
    }

    private Control BuildSidebar()
    {
        var rail = Grid(1, 28, 44, 52, 50, 0, 30, 22);
        rail.BackColor = Sidebar;
        rail.Padding = new Padding(20, 20, 20, 14);
        rail.Controls.Add(Caption("ЛИЧНОЕ  /  БЛОКНОТ", Gold), 0, 0);
        rail.Controls.Add(new Label { Text = "Аудиозаметки", Font = _brand, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 1);
        ConfigureButton(_newNote, "+  Новая заметка", CreateNote, prominent: true);
        _newNote.Dock = DockStyle.Fill;
        _newNote.Margin = new Padding(0, 2, 0, 10);
        rail.Controls.Add(_newNote, 0, 2);
        ConfigureInput(_search, "Поиск заметок…", Surface);
        var searchBox = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0, 4, 0, 12), Padding = new Padding(10, 7, 10, 4) };
        AddInputHint(searchBox, _search, "Поиск заметок…", new Point(11, 7));
        rail.Controls.Add(searchBox, 0, 3);
        ConfigureList(_noteList, Sidebar, 54);
        _noteList.AccessibleName = "Список заметок";
        _noteList.DrawItem += DrawNote;
        rail.Controls.Add(_noteList, 0, 4);
        StyleCaption(_count, Muted);
        rail.Controls.Add(_count, 0, 5);
        rail.Controls.Add(Caption("●  Хранится на этом ПК", Green), 0, 6);
        return rail;
    }

    private void BuildEditor()
    {
        ConfigureGrid(_editor, 1, 40, 54, 29, 0, 194);
        _editor.Padding = new Padding(28, 20, 28, 20);
        _workspace.Controls.Add(_editor);
        var header = Grid(2, 0);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(Caption("ЗАМЕТКА", Gold), 0, 0);
        ConfigureButton(_editNote, "Редактировать", () =>
        {
            SetEditMode(!_editing);
            if (_editing) _text.Focus();
        });
        ConfigureButton(_deleteNote, "Удалить заметку", DeleteNote, foreground: Muted);
        header.Controls.Add(ButtonRow(_editNote, _deleteNote), 1, 0);
        _editor.Controls.Add(header, 0, 0);

        ConfigureInput(_title, "Название", Canvas);
        _title.PlaceholderText = "Название";
        _title.Font = _heading;
        _title.Margin = new Padding(0, 6, 0, 0);
        _editor.Controls.Add(_title, 0, 1);
        var metadata = Grid(2, 0);
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        StyleCaption(_date, Muted);
        StyleCaption(_saveStatus, Muted);
        _saveStatus.TextAlign = ContentAlignment.MiddleRight;
        metadata.Controls.Add(_date, 0, 0);
        metadata.Controls.Add(_saveStatus, 1, 0);
        _editor.Controls.Add(metadata, 0, 2);

        ConfigureInput(_text, "Текст заметки", Canvas);
        _text.Multiline = true;
        _text.AcceptsReturn = true;
        var noteBody = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 12) };
        _writingArea.Dock = DockStyle.Fill;
        AddInputHint(_writingArea, _text, "Начните писать…", Point.Empty);
        _preview.Dock = DockStyle.Fill;
        _preview.BackColor = Canvas;
        _preview.ForeColor = Ink;
        _preview.AccessibleName = "Предпросмотр заметки";
        noteBody.Controls.Add(_writingArea);
        noteBody.Controls.Add(_preview);
        _editor.Controls.Add(noteBody, 0, 3);
        _editor.Controls.Add(BuildAudioPanel(), 0, 4);
    }

    private Control BuildAudioPanel()
    {
        var panel = Grid(1, 39, 0, 38);
        panel.BackColor = Surface;
        panel.Padding = new Padding(12, 8, 12, 8);
        var header = Grid(2, 0);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(Caption("АУДИОВЛОЖЕНИЯ", Gold), 0, 0);
        ConfigureButton(_record, "●  Записать", ToggleRecording, prominent: true);
        ConfigureButton(_import, "Импорт…", ImportAudio);
        header.Controls.Add(ButtonRow(_record, _import), 1, 0);
        panel.Controls.Add(header, 0, 0);

        ConfigureList(_clips, Surface, 28);
        _clips.AccessibleName = "Список аудиовложений";
        _clips.DisplayMember = nameof(AudioClip.Name);
        _clips.DrawItem += DrawClip;
        _clips.Margin = new Padding(0, 4, 0, 3);
        panel.Controls.Add(_clips, 0, 1);

        var footer = Grid(2, 0);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleCaption(_audioStatus, Muted);
        footer.Controls.Add(_audioStatus, 0, 0);
        ConfigureButton(_play, "▶  Слушать", TogglePlayback, foreground: Gold);
        ConfigureButton(_deleteClip, "Удалить аудио", DeleteClip, foreground: Muted);
        ConfigureButton(_transcribe, "Распознать", TranscribeClip, foreground: Gold);
        footer.Controls.Add(ButtonRow(_play, _transcribe, _deleteClip), 1, 0);
        panel.Controls.Add(footer, 0, 2);
        return panel;
    }

    private void BuildEmptyState()
    {
        ConfigureGrid(_empty, 1, 0);
        _empty.Padding = new Padding(24);
        var card = Grid(1, 28, 58, 44, 44);
        card.Dock = DockStyle.None;
        card.Anchor = AnchorStyles.None;
        card.Size = new Size(420, 174);
        var eyebrow = Caption("ТЕКСТ  /  ГОЛОС", Gold);
        eyebrow.TextAlign = ContentAlignment.MiddleCenter;
        card.Controls.Add(eyebrow, 0, 0);
        card.Controls.Add(new Label { Text = "Место для ваших мыслей", Font = _heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, 0, 1);
        var description = Caption("Напишите заметку или запишите голос.", Muted);
        description.TextAlign = ContentAlignment.MiddleCenter;
        card.Controls.Add(description, 0, 2);
        var create = new Button();
        ConfigureButton(create, "+  Создать заметку", CreateNote, prominent: true);
        create.Anchor = AnchorStyles.None;
        card.Controls.Add(create, 0, 3);
        _empty.Controls.Add(card, 0, 0);
        _workspace.Controls.Add(_empty);
    }

    private void ShowNote(Note? note)
    {
        StopPlayback();
        _active = note;
        _loadingEditor = true;
        _title.Text = note?.Title ?? "";
        _text.Text = note?.Text ?? "";
        _title.SelectionStart = 0;
        _text.SelectionStart = 0;
        _loadingEditor = false;
        _editor.Visible = note != null;
        _empty.Visible = note == null;
        SetEditMode(false);
        UpdateDate();
        UpdateSaveStatus();
        RefreshClips();
    }

    private void SetEditMode(bool editing)
    {
        _editing = editing;
        _title.ReadOnly = !editing;
        _title.TabStop = editing;
        _title.BackColor = Canvas;
        _title.PlaceholderText = editing ? "Название" : "Без названия";
        _writingArea.Visible = editing;
        _preview.Visible = !editing;
        _editNote.Text = editing ? "Предпросмотр" : "Редактировать";
        if (!editing && _active != null) UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_active is { } note) _preview.Render(_text.Text, Gold, Muted, note.Clips);
    }

    private void CreateNote()
    {
        if (_audio.IsRecording) return;
        var note = new Note();
        _notes.Add(note);
        _search.Clear();
        ShowNote(note);
        MarkDirty();
        RefreshNotes();
        SetEditMode(true);
        _title.Focus();
    }

    private void DeleteNote()
    {
        if (_active is not { } note || _audio.IsRecording || !Confirm($"Удалить заметку «{note.DisplayTitle}» вместе с её аудио?")) return;
        StopPlayback();
        _notes.Remove(note);
        MarkDirty();
        if (!SaveNotes(showError: true))
        {
            _notes.Add(note);
            MarkDirty();
            return;
        }
        foreach (var clip in note.Clips) DeleteAudioFile(clip);
        ShowNote(VisibleNotes().FirstOrDefault() ?? _notes.MaxBy(item => item.UpdatedAt));
        RefreshNotes();
    }

    private void RefreshNotes()
    {
        _refreshingList = true;
        _noteList.BeginUpdate();
        try
        {
            var visible = VisibleNotes().ToList();
            var top = _noteList.Items.Count > 0 ? _noteList.Items[_noteList.TopIndex] as Note : null;
            if (!_noteList.Items.Cast<Note>().SequenceEqual(visible))
            {
                _noteList.Items.Clear();
                _noteList.Items.AddRange(visible.ToArray());
            }
            var selected = _active == null ? -1 : visible.IndexOf(_active);
            var oldSelection = _noteList.SelectedIndex;
            _noteList.SelectedIndex = selected;
            if (top != null && selected == oldSelection && visible.IndexOf(top) is var index && index >= 0)
                _noteList.TopIndex = index;
            _count.Text = string.IsNullOrWhiteSpace(_search.Text)
                ? $"Всего заметок: {_notes.Count}"
                : $"Найдено: {visible.Count} из {_notes.Count}";
        }
        finally
        {
            _noteList.EndUpdate();
            _noteList.Invalidate();
            _refreshingList = false;
        }
    }

    private IEnumerable<Note> VisibleNotes()
    {
        var query = _search.Text.Trim();
        return _notes.Where(note => note.DisplayTitle.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                                 || note.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                     .OrderByDescending(note => note.UpdatedAt);
    }

    private void EditorChanged()
    {
        if (_loadingEditor || _active is not { } note) return;
        note.Title = _title.Text;
        note.Text = _text.Text;
        TouchNote();
    }

    private void TouchNote()
    {
        if (_active == null) return;
        _active.UpdatedAt = DateTimeOffset.Now;
        UpdateDate();
        MarkDirty();
    }

    private void MarkDirty()
    {
        _dirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
        UpdateSaveStatus();
    }

    private bool SaveNotes(bool showError = false)
    {
        if (!_dirty) return true;
        try
        {
            _store.Save(_notes);
            _dirty = false;
            UpdateSaveStatus();
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _saveStatus.Text = "Не удалось сохранить";
            _saveStatus.ForeColor = Red;
            if (showError) ShowError("Не удалось сохранить заметки.", ex);
            return false;
        }
    }

    private void UpdateDate() => _date.Text = _active == null ? "" : $"Изменено: {_active.UpdatedAt.LocalDateTime:dd.MM.yyyy  ·  HH:mm}";

    private void UpdateSaveStatus()
    {
        _saveStatus.Text = _dirty ? "Сохранение…" : "Сохранено";
        _saveStatus.ForeColor = _dirty ? Muted : Green;
    }

    private void RefreshClips(AudioClip? select = null)
    {
        _clips.Items.Clear();
        if (_active != null) _clips.Items.AddRange(_active.Clips.ToArray());
        if (select != null) _clips.SelectedItem = select;
        else if (_clips.Items.Count > 0) _clips.SelectedIndex = 0;
        UpdateAudioControls();
    }

    private void ToggleRecording()
    {
        if (_active == null) return;
        if (_audio.IsRecording)
        {
            FinishRecording();
            return;
        }
        StopPlayback();
        try
        {
            _audio.StartRecording();
            _recordingTime.Restart();
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowError("Не удалось начать запись. Проверьте микрофон и разрешения Windows.", ex);
        }
        UpdateAudioControls();
    }

    private void FinishRecording()
    {
        if (_active == null) return;
        var clip = _store.NewClip($"Запись {DateTime.Now:dd.MM · HH:mm:ss}", ".wav");
        try
        {
            _audio.SaveRecording(_store.AudioPath(clip));
            AddClip(clip);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowError("Не удалось завершить запись.", ex);
        }
        finally
        {
            _recordingTime.Reset();
            UpdateAudioControls();
        }
    }

    private void ImportAudio()
    {
        if (_active == null || _audio.IsRecording) return;
        using var picker = new OpenFileDialog
        {
            Title = "Импорт аудио в заметку",
            Filter = "Аудиофайлы WAV и MP3|*.wav;*.mp3|WAV|*.wav|MP3|*.mp3"
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        StopPlayback();
        var clip = _store.NewClip(Path.GetFileName(picker.FileName), Path.GetExtension(picker.FileName).ToLowerInvariant());
        try
        {
            _audio.CheckFile(picker.FileName);
            File.Copy(picker.FileName, _store.AudioPath(clip));
            AddClip(clip);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowError("Не удалось импортировать аудио.", ex);
        }
    }

    private void AddClip(AudioClip clip)
    {
        _active!.Clips.Add(clip);
        TouchNote();
        RefreshClips(clip);
        SaveNotes(showError: true);
        RefreshNotes();
    }

    private void DeleteClip()
    {
        if (_active is not { } note || _clips.SelectedItem is not AudioClip clip || _audio.IsRecording || !Confirm($"Удалить «{clip.Name}» из заметки?")) return;
        if (_playing == clip) StopPlayback();
        var index = note.Clips.IndexOf(clip);
        var originalText = note.Text;
        note.Clips.RemoveAt(index);
        note.Text = MarkdownAudio.Remove(note.Text, clip);
        TouchNote();
        if (!SaveNotes(showError: true))
        {
            note.Clips.Insert(index, clip);
            note.Text = originalText;
            MarkDirty();
            return;
        }
        if (note.Text != originalText)
        {
            _loadingEditor = true;
            _text.Text = note.Text;
            _loadingEditor = false;
            if (!_editing) UpdatePreview();
        }
        DeleteAudioFile(clip);
        RefreshClips();
        RefreshNotes();
    }

    private void DeleteAudioFile(AudioClip clip)
    {
        try { File.Delete(_store.AudioPath(clip)); }
        catch (Exception ex) when (IsFileError(ex)) { ShowError("Вложение убрано из заметок, но его файл не удалён.", ex); }
    }

    private void TogglePlayback()
    {
        if (_clips.SelectedItem is AudioClip clip) ToggleClipPlayback(clip);
    }

    private void ToggleClipPlayback(AudioClip clip)
    {
        if (_audio.IsRecording) return;
        _clips.SelectedItem = clip;
        if (_playing == clip)
        {
            StopPlayback();
            return;
        }
        try
        {
            _audio.Play(_store.AudioPath(clip));
            _playing = clip;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            StopPlayback();
            ShowError("Не удалось воспроизвести аудио.", ex);
        }
        UpdateAudioControls();
    }

    private void TranscribeClip()
    {
        if (_audio.IsRecording || _clips.SelectedItem is not AudioClip clip) return;
        StopPlayback();

        using var cancellation = new CancellationTokenSource();
        using var dialog = new Form
        {
            Text = "Расшифровка аудио", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(600, 360), MinimumSize = new Size(390, 240),
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            BackColor = Canvas, ForeColor = Ink, Font = _body, ShowInTaskbar = false
        };
        var layout = Grid(1, 32, 0, 40);
        layout.Padding = new Padding(16);
        dialog.Controls.Add(layout);
        var status = Caption("Whisper Base распознаёт речь на CPU…", Muted);
        layout.Controls.Add(status, 0, 0);
        var preview = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true };
        ConfigureInput(preview, "Текст расшифровки", Surface);
        layout.Controls.Add(preview, 0, 1);

        var insert = new Button { Enabled = false, DialogResult = DialogResult.OK };
        ConfigureButton(insert, "Добавить в заметку", () => { }, prominent: true);
        var close = new Button { DialogResult = DialogResult.Cancel };
        ConfigureButton(close, "Отменить", () => { });
        dialog.CancelButton = close;
        layout.Controls.Add(ButtonRow(insert, close), 0, 2);

        var running = true;
        dialog.FormClosing += (_, e) =>
        {
            if (!running) return;
            e.Cancel = true;
            cancellation.Cancel();
            status.Text = "Останавливаем распознавание…";
            close.Enabled = false;
        };
        dialog.Shown += async (_, _) =>
        {
            try
            {
                var result = await _whisper.TranscribeAsync(_store.AudioPath(clip), cancellation.Token);
                if (cancellation.IsCancellationRequested) return;
                preview.Text = result.ReplaceLineEndings();
                preview.ReadOnly = result.Length == 0;
                insert.Enabled = result.Length > 0;
                status.Text = result.Length == 0 ? "Речь не распознана." : "Проверьте текст перед добавлением.";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) when (IsFileError(ex))
            {
                status.Text = "Не удалось распознать аудио.";
                preview.Text = ex.Message.ReplaceLineEndings();
            }
            finally
            {
                running = false;
                close.Text = "Закрыть";
                if (cancellation.IsCancellationRequested) dialog.Close();
            }
        };

        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(preview.Text))
        {
            var separator = string.IsNullOrWhiteSpace(_text.Text) ? "" : Environment.NewLine + Environment.NewLine;
            _text.AppendText(separator + preview.Text.Trim());
            if (_editing) _text.Focus();
            else UpdatePreview();
        }
    }

    private void StopPlayback()
    {
        _audio.StopPlayback();
        _playing = null;
        UpdateAudioControls();
    }

    private void UpdateAudioProgress()
    {
        if (_audio.IsRecording)
        {
            var elapsed = _recordingTime.Elapsed;
            _audioStatus.Text = $"●  Запись  {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        }
        if (_playing == null) return;
        try { if (!_audio.IsPlaying) StopPlayback(); }
        catch (IOException ex)
        {
            StopPlayback();
            ShowError("Воспроизведение прервано.", ex);
        }
    }

    private void UpdateAudioControls()
    {
        var recording = _audio.IsRecording;
        var hasSelection = _clips.SelectedItem is AudioClip;
        _noteList.Enabled = _search.Enabled = _newNote.Enabled = _deleteNote.Enabled = _import.Enabled = !recording;
        _play.Enabled = _deleteClip.Enabled = _transcribe.Enabled = !recording && hasSelection;
        _record.Text = recording ? "■  Завершить" : "●  Записать";
        _record.BackColor = recording ? Red : Gold;
        _play.Text = _playing != null && _playing == _clips.SelectedItem as AudioClip ? "■  Остановить" : "▶  Слушать";
        _audioStatus.ForeColor = recording ? Red : _playing != null ? Green : Muted;
        _audioStatus.Text = recording ? "●  Запись  00:00" : _playing != null ? $"▶  {_playing.Name}"
            : _clips.Items.Count == 0 ? "Пока нет аудио · WAV / MP3" : $"Вложений: {_clips.Items.Count}";
        _clips.Invalidate();
    }

    private bool Confirm(string message) => MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void ShowError(string message, Exception ex) => MessageBox.Show(this, $"{message}\n\n{ex.Message}",
        Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var enabled = 1;
        if (DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.N: CreateNote(); return true;
            case Keys.Control | Keys.F: if (_search.Enabled) { _search.Focus(); _search.SelectAll(); } return true;
            case Keys.Control | Keys.S: SaveNotes(showError: true); RefreshNotes(); return true;
            case Keys.Enter when _clips.Focused: TogglePlayback(); return true;
            case Keys.Enter when _preview.Focused && _preview.AudioAtCaret is { } clip: ToggleClipPlayback(clip); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _saveTimer.Dispose();
            _audioTimer.Dispose();
            _audio.Dispose();
        }
        base.Dispose(disposing);
        if (!disposing) return;
        foreach (var font in new[] { _heading, _brand, _body, _small, _bold }) font.Dispose();
    }

    private void DrawNote(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || _noteList.Items[e.Index] is not Note note) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        var bounds = e.Bounds;
        Fill(e.Graphics, selected ? Surface : Sidebar, bounds);
        if (selected) Fill(e.Graphics, Gold, new Rectangle(bounds.X, bounds.Y + 4, 3, bounds.Height - 8));
        else Fill(e.Graphics, Line, new Rectangle(bounds.X + 11, bounds.Bottom - 1, bounds.Width - 22, 1));
        var rowHeight = (bounds.Height - 10) / 2;
        var titleBounds = new Rectangle(bounds.X + 11, bounds.Y + 5, bounds.Width - 22, rowHeight);
        var detailsBounds = new Rectangle(titleBounds.X, titleBounds.Bottom, titleBounds.Width, rowHeight);
        var details = $"{note.UpdatedAt.LocalDateTime:dd.MM · HH:mm}   /   Аудио: {note.Clips.Count}";
        DrawLine(e.Graphics, note.DisplayTitle, _bold, titleBounds, selected ? Gold : Ink);
        DrawLine(e.Graphics, details, _small, detailsBounds, Muted);
        e.DrawFocusRectangle();
    }

    private void DrawClip(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || _clips.Items[e.Index] is not AudioClip clip) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        Fill(e.Graphics, selected ? Line : Surface, e.Bounds);
        var label = _playing == clip ? $"▶  {clip.Name}" : $"♪  {clip.Name}";
        DrawLine(e.Graphics, label, _small, Rectangle.Inflate(e.Bounds, -9, 0), _playing == clip ? Green : Ink);
        e.DrawFocusRectangle();
        if (e.Index == _clipDropIndex)
            Fill(e.Graphics, Gold, new Rectangle(e.Bounds.X, e.Bounds.Top, e.Bounds.Width, 2));
        else if (_clipDropIndex == _clips.Items.Count && e.Index == _clipDropIndex - 1)
            Fill(e.Graphics, Gold, new Rectangle(e.Bounds.X, e.Bounds.Bottom - 2, e.Bounds.Width, 2));
    }

    private static void DrawLine(Graphics graphics, string text, Font font, Rectangle bounds, Color color) =>
        TextRenderer.DrawText(graphics, text, font, bounds, color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

    private static void Fill(Graphics graphics, Color color, Rectangle bounds)
    {
        using var brush = new SolidBrush(color);
        graphics.FillRectangle(brush, bounds);
    }

    private TableLayoutPanel Grid(int columns, params int[] rows)
    {
        var grid = new TableLayoutPanel();
        ConfigureGrid(grid, columns, rows);
        return grid;
    }

    private static void ConfigureGrid(TableLayoutPanel grid, int columns, params int[] rows)
    {
        grid.Dock = DockStyle.Fill;
        grid.Margin = Padding.Empty;
        grid.ColumnCount = columns;
        if (columns == 1) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (rows.Length == 0) rows = [0];
        grid.RowCount = rows.Length;
        foreach (var height in rows)
            grid.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
    }

    private Label Caption(string text, Color color)
    {
        var label = new Label { Text = text };
        StyleCaption(label, color);
        return label;
    }

    private void StyleCaption(Label label, Color color)
    {
        label.Dock = DockStyle.Fill;
        label.Margin = Padding.Empty;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.AutoEllipsis = true;
        label.Font = _small;
        label.ForeColor = color;
    }

    private void ConfigureButton(Button button, string text, Action onClick, bool prominent = false, Color? foreground = null)
    {
        button.Text = text;
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.MinimumSize = new Size(0, 32);
        button.Padding = new Padding(8, 1, 8, 1);
        button.Margin = new Padding(6, 1, 0, 0);
        button.Font = _small;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = prominent ? Color.FromArgb(0xd7, 0x99, 0x21) : Line;
        button.ForeColor = prominent ? Canvas : foreground ?? Ink;
        button.BackColor = prominent ? Gold : Surface;
        button.Cursor = Cursors.Hand;
        button.Click += (_, _) => onClick();
    }

    private static FlowLayoutPanel ButtonRow(params Button[] buttons)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        row.Controls.AddRange(buttons);
        return row;
    }

    private static void ConfigureList(ListBox list, Color background, int itemHeight)
    {
        list.Dock = DockStyle.Fill;
        list.Margin = Padding.Empty;
        list.BorderStyle = BorderStyle.None;
        list.BackColor = background;
        list.ForeColor = Ink;
        list.IntegralHeight = false;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = itemHeight;
    }

    private static void ConfigureInput(TextBox input, string placeholder, Color background)
    {
        input.Dock = DockStyle.Fill;
        input.Margin = Padding.Empty;
        input.BorderStyle = BorderStyle.None;
        input.BackColor = background;
        input.ForeColor = Ink;
        input.AccessibleName = placeholder.TrimEnd('…');
    }

    private sealed class NoteTextBox : TextBox
    {
        private const int EmLineScroll = 0x00B6;
        private int _wheelDelta;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e is HandledMouseEventArgs { Handled: true }) return;

            // The native edit control ignores the wheel when its scrollbar is hidden.
            _wheelDelta += e.Delta;
            var steps = _wheelDelta / SystemInformation.MouseWheelScrollDelta;
            _wheelDelta %= SystemInformation.MouseWheelScrollDelta;
            var lines = SystemInformation.MouseWheelScrollLines;
            if (lines == -1) lines = Math.Max(1, ClientSize.Height / Font.Height - 1);
            if (steps != 0 && lines > 0) SendMessage(Handle, EmLineScroll, 0, -steps * lines);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern nint SendMessage(nint handle, int message, nint wParam, nint lParam);
    }

    private static void AddInputHint(Panel panel, TextBox input, string text, Point location)
    {
        var hint = new Label { Text = text, ForeColor = Muted, AutoSize = true, Cursor = Cursors.IBeam, Location = location };
        hint.Click += (_, _) => input.Focus();
        void UpdateHint() => hint.Visible = input.TextLength == 0 && !input.Focused;
        input.TextChanged += (_, _) => UpdateHint();
        input.GotFocus += (_, _) => UpdateHint();
        input.LostFocus += (_, _) => UpdateHint();
        panel.Controls.Add(input);
        panel.Controls.Add(hint);
        hint.BringToFront();
    }
}
