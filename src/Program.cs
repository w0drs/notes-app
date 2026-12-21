namespace AudioNotes;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\AudioNotes.SingleInstance", out var firstInstance);
        if (!firstInstance)
        {
            MessageBox.Show("Аудиозаметки уже открыты.", "Аудиозаметки");
            return;
        }
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioNotes");
            using var form = new MainForm(new NoteStore(folder));
            Application.Run(form);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            MessageBox.Show($"Не удалось загрузить заметки. Файлы не изменены.\n\n{ex.Message}",
                "Аудиозаметки", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
