using System.IO;
using System.Windows.Threading;
using NotchPC.App.Infrastructure;
using NotchPC.Core.Localization;
using NotchPC.Core.Settings;
using NotchPC.Platform.Security;

namespace NotchPC.App.Notes;

/// <summary>
/// The quick note tab: one text that saves itself (a second after typing stops, and on exit), encrypted with
/// DPAPI for the current Windows user like the clipboard history (%AppData%\NotchPC\note.dat).
/// </summary>
internal sealed class NotesViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _save;
    private string _text = "";
    private bool _dirty;

    public NotesViewModel()
    {
        _save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _save.Tick += (_, _) => Save();
        _text = Load();
        Loc.CultureChanged += (_, _) => Raise(nameof(CountText));
    }

    public static string FilePath => Path.Combine(SettingsStore.DefaultDirectory, "note.dat");

    public string Text
    {
        get => _text;
        set
        {
            if (value == _text)
            {
                return;
            }

            _text = value ?? "";
            _dirty = true;
            _save.Stop();
            _save.Start();
            Raise(nameof(Text));
            Raise(nameof(CountText));
            Raise(nameof(IsEmpty));
        }
    }

    public bool IsEmpty => _text.Length == 0;

    public string CountText => Loc.Format("Notes.Count", _text.Length);

    public void Clear() => Text = "";

    public void Copy()
    {
        if (_text.Length > 0)
        {
            try
            {
                System.Windows.Clipboard.SetText(_text);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
            }
        }
    }

    public void Dispose()
    {
        _save.Stop();
        Save();
    }

    private static string Load()
    {
        try
        {
            return File.Exists(FilePath) ? Dpapi.TryUnprotect(File.ReadAllText(FilePath)) ?? "" : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Reading the note failed", ex);
            return "";
        }
    }

    private void Save()
    {
        _save.Stop();
        if (!_dirty)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (_text.Length == 0)
            {
                File.Delete(FilePath);
            }
            else
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Dpapi.Protect(_text));
                File.Move(tmp, FilePath, overwrite: true);
            }

            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Saving the note failed", ex);
        }
    }
}
