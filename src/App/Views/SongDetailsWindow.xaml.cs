using System.Windows;

namespace PPlusTracklistEditor.App.Views;

/// <summary>Edit a library song's display title and notes.</summary>
public partial class SongDetailsWindow : Window
{
    public SongDetailsWindow(string fileName, string? title, string? notes)
    {
        InitializeComponent();
        FileText.Text = $"File: {fileName}";
        TitleBox.Text = title ?? "";
        TitleHint.Text = $"Leave empty to use the file name (\"{fileName}\").";
        NotesBox.Text = notes ?? "";
        Loaded += (_, _) => { TitleBox.Focus(); TitleBox.SelectAll(); };
    }

    public string SongTitle => TitleBox.Text.Trim();
    public string SongNotes => NotesBox.Text.Trim();

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
