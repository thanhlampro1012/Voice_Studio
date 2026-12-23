using System.Windows;
using System.Windows.Automation;

namespace VoiceStudio.App.Views;

/// <summary>Hỏi một cái tên.</summary>
public partial class TextPromptDialog : Window
{
    private readonly bool _isEnglish;

    public TextPromptDialog(string prompt, string initialValue = "", bool isEnglish = false)
    {
        InitializeComponent();
        _isEnglish = isEnglish;
        Title = "Voice Studio";
        PromptLabel.Text = prompt;
        InputTextBox.Text = initialValue;
        AutomationProperties.SetName(InputTextBox, prompt);
        CancelBtn.Content = isEnglish ? "Cancel" : "Thôi";
        SaveBtn.Content = isEnglish ? "Save" : "Lưu";
        Loaded += (_, _) =>
        {
            InputTextBox.Focus();
            InputTextBox.SelectAll();
        };
    }

    public string ResultText => InputTextBox.Text.Trim();

    private void OnConfirmClicked(object sender, RoutedEventArgs e)
    {
        if (ResultText.Length == 0)
        {
            ErrorText.Text = _isEnglish ? "Type a name first." : "Gõ một cái tên đã.";
            ErrorText.Visibility = Visibility.Visible;
            InputTextBox.Focus();
            return;
        }

        DialogResult = true;
    }
}
