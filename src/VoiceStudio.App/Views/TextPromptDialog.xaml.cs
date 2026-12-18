using System.Windows;

namespace VoiceStudio.App.Views;

public partial class TextPromptDialog : Window
{
    private readonly bool _isEnglish;

    public TextPromptDialog(string title, string prompt, string initialValue = "", bool isEnglish = false)
    {
        InitializeComponent();
        _isEnglish = isEnglish;
        Title = title;
        PromptLabel.Text = prompt;
        InputTextBox.Text = initialValue;
        InputTextBox.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, prompt);
        CancelBtn.Content = isEnglish ? "Cancel" : "Hủy";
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
        if (string.IsNullOrWhiteSpace(InputTextBox.Text))
        {
            var msg = _isEnglish ? "Preset name cannot be empty." : "Tên không được để trống.";
            MessageBox.Show(this, msg, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }
}
