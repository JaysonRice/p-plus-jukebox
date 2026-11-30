using System.Windows;
using System.Windows.Controls;
using PPlusTracklistEditor.App.Services;
using PPlusTracklistEditor.Core.Library;

namespace PPlusTracklistEditor.App.Views;

/// <summary>Asks for a music folder (with a check and a preview of what's in it) and a name for the new build.</summary>
public partial class ImportFolderWindow : Window
{
    public ImportFolderWindow() => InitializeComponent();

    /// <summary>The opened folder, once a valid one is chosen.</summary>
    public MusicFolder? Folder { get; private set; }
    public string BuildName => NameBox.Text.Trim();

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        string? picked = Dialogs.PickFolder(this, "Choose a music folder (with \"strm\" and \"tracklist\" inside)", Folder?.Root);
        if (picked is null) return;
        FolderBox.Text = picked;
        try
        {
            Folder = MusicFolder.Open(picked);
            int songs = Directory.EnumerateFiles(Folder.StrmDir, "*.brstm", SearchOption.AllDirectories).Count();
            int stages = Folder.TracklistNames().Count();
            StatusText.Text = $"✓ Found {songs} songs and {stages} stage song lists.";
            if (NameBox.Text.Length == 0 || !NameBox.IsEnabled) NameBox.Text = Path.GetFileName(picked.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            NameBox.IsEnabled = true;
        }
        catch (MusicLibraryException ex)
        {
            Folder = null;
            StatusText.Text = "That folder can't be imported. " + ex.Message;
            NameBox.IsEnabled = false;
        }
        UpdateImportButton();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateImportButton();

    private void UpdateImportButton()
    {
        if (ImportButton is not null) ImportButton.IsEnabled = Folder is not null && BuildName.Length > 0;
    }

    private void Import_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
