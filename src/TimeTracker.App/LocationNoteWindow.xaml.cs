using System.Windows;
using System.Windows.Controls;
using TimeTracker.Core;

namespace TimeTracker.App;

/// <summary>
/// Where the reason for an after-midday office arrival is typed (§5). "Later" closes it
/// without saving, and the caller decides when to ask again.
/// </summary>
public partial class LocationNoteWindow : Window
{
    public LocationNoteWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => { NoteBox.Focus(); };
    }

    public string Note { get; private set; } = string.Empty;

    private void OnNoteChanged(object sender, TextChangedEventArgs e)
    {
        if (LocationNotePrompt.Clean(NoteBox.Text) is not null) ErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (LocationNotePrompt.Clean(NoteBox.Text) is not { } note)
        {
            ErrorText.Visibility = Visibility.Visible;
            NoteBox.Focus();
            return;
        }

        Note = note;
        DialogResult = true;
    }

    private void OnLater(object sender, RoutedEventArgs e) => DialogResult = false;
}
