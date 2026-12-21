using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AudioNotes;

internal sealed class WhisperService
{
    private const string Model = "ggml-base-q5_1.bin";
    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioNotes", "whisper");

    public async Task<string> TranscribeAsync(string audioPath, CancellationToken cancellationToken)
    {
        var executable = Path.Combine(_folder, "whisper-cli.exe");
        if (!File.Exists(executable) || !File.Exists(Path.Combine(_folder, Model)))
            throw new IOException($"Для распознавания нужны whisper-cli.exe, его DLL и {Model} в папке:\n{_folder}\n\nИнструкция по установке — в README.md.");

        // Relative ASCII paths also work with CLI builds that cannot open Unicode filenames.
        var job = $"job-{Guid.NewGuid():N}";
        var workspace = Path.Combine(_folder, job);
        Directory.CreateDirectory(workspace);
        try
        {
            var input = Path.Combine(job, "audio" + Path.GetExtension(audioPath).ToLowerInvariant());
            var output = Path.Combine(job, "transcript");
            await using (var source = File.OpenRead(audioPath))
            await using (var destination = File.Create(Path.Combine(_folder, input)))
                await source.CopyToAsync(destination, cancellationToken);

            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = _folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var argument in new[] { "-m", Model, "-f", input, "-l", "auto", "-ng", "-otxt", "-of", output })
                start.ArgumentList.Add(argument);

            cancellationToken.ThrowIfCancellationRequested();
            using var process = Start(start);
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var stderr = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync();
                await Task.WhenAll(stdout, stderr);
                throw;
            }

            await stdout;
            var diagnostics = (await stderr).Trim();
            cancellationToken.ThrowIfCancellationRequested();
            var transcript = Path.Combine(_folder, output + ".txt");
            if (process.ExitCode != 0 || !File.Exists(transcript))
            {
                var details = diagnostics[Math.Max(0, diagnostics.Length - 1000)..];
                throw new IOException($"Whisper не создал расшифровку (код 0x{process.ExitCode:X8}).\n{details}");
            }
            return (await File.ReadAllTextAsync(transcript, Encoding.UTF8, cancellationToken)).Trim();
        }
        finally
        {
            try { Directory.Delete(workspace, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static Process Start(ProcessStartInfo start)
    {
        try { return Process.Start(start) ?? throw new IOException("Не удалось запустить Whisper."); }
        catch (Win32Exception ex) { throw new IOException($"Не удалось запустить Whisper: {ex.Message}", ex); }
    }
}
