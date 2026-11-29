using System.Diagnostics;
using System.IO;
using NAudio.Wave;

namespace ServoAnimator;

internal static class RecordedVoiceConverter
{
    // Applio loads a substantial model; do not launch competing conversions for successive takes.
    private static readonly System.Threading.SemaphoreSlim Gate = new(1, 1);

    internal static async Task<string> ConvertAsync(string input, string applioFolder, ApplioVoiceSettings settings, string script = null)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            input = Path.GetFullPath(input);
            script = Path.GetFullPath(script ?? Path.Combine(AppContext.BaseDirectory, "Scripts", "ConvertOneFileToJohnny5.bat"));
            if (string.IsNullOrWhiteSpace(applioFolder) || !Path.IsPathFullyQualified(applioFolder))
                throw new IOException("Select an Applio installation folder in the recording window.");
            if (string.IsNullOrWhiteSpace(settings.Model) || string.IsNullOrWhiteSpace(settings.Index))
                throw new IOException("Select a voice model and index in the recording window.");
            string applio = Path.TrimEndingDirectorySeparator(Path.GetFullPath(applioFolder));
            string model = Path.GetFullPath(settings.Model, applio);
            string index = Path.GetFullPath(settings.Index, applio);
            if (!File.Exists(Path.Combine(applio, "env", "python.exe")) || !File.Exists(Path.Combine(applio, "core.py")))
                throw new IOException("The selected Applio folder must contain core.py and env\\python.exe: " + applio);
            if (!File.Exists(model)) throw new FileNotFoundException("Voice model not found: " + model, model);
            if (!File.Exists(index)) throw new FileNotFoundException("Voice index not found: " + index, index);
            if (!File.Exists(script)) throw new FileNotFoundException("The voice conversion script is missing.", script);
            if (!File.Exists(input)) throw new FileNotFoundException("The recorded audio file is missing.", input);
            // The batch uses CALL, which expands its arguments twice.
            char[] shellSyntax = "&|<>^%!\"\r\n".ToCharArray();
            if (new[] { input, script, applio, model, index }.Any(path => path.IndexOfAny(shellSyntax) >= 0))
                throw new InvalidOperationException("Voice conversion paths cannot contain & | < > ^ % ! or quotation marks.");
            string output = Path.Combine(Path.GetDirectoryName(input), Path.GetFileNameWithoutExtension(input) + "_j5.wav");
            if (File.Exists(output))
                output = Path.Combine(Path.GetDirectoryName(input),
                    Path.GetFileNameWithoutExtension(input) + "_j5-" + Guid.NewGuid().ToString("N")[..8] + ".wav");
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                Arguments = "/d /v:off /s /c \"\"%J5_CONVERTER%\" \"%J5_APPLIO%\" \"%J5_MODEL%\" \"%J5_INDEX%\" \"%J5_INPUT%\"\"",
                WorkingDirectory = Path.GetDirectoryName(script),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.Environment["J5_NOPAUSE"] = "1";
            start.Environment["J5_CONVERTER"] = script;
            start.Environment["J5_INPUT"] = input;
            start.Environment["J5_OUTPUT"] = output;
            start.Environment["J5_APPLIO"] = applio;
            start.Environment["J5_MODEL"] = model;
            start.Environment["J5_INDEX"] = index;
            start.Environment["J5_PITCH"] = Math.Clamp(settings.Pitch, -24, 24)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var process = Process.Start(start) ?? throw new IOException("Could not start the voice converter.");
            // Drain both streams concurrently without retaining large Python progress logs in memory.
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            await Task.WhenAll(process.WaitForExitAsync(), stdout, stderr).ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new IOException($"Voice converter exited with code {process.ExitCode}. Check the Applio folder, model and index in the recording window.");
            if (!File.Exists(output)) throw new IOException("The converter did not create " + Path.GetFileName(output) + ".");
            using var wave = new WaveFileReader(output);
            if (wave.Length <= 0 || wave.TotalTime <= TimeSpan.Zero)
                throw new IOException("The converted WAV contains no audio.");
            return output;
        }
        finally { Gate.Release(); }
    }
}
