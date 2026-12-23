using System.Windows;

namespace VoiceStudio.App.Views;

/// <summary>Hỏi lại trước khi làm việc không quay lại được. Phím Enter và Esc đều chọn cách an toàn.</summary>
public partial class AskDialog : Window
{
    public AskDialog(string heading, string body, string yes, string no)
    {
        InitializeComponent();
        Heading.Text = heading;
        Body.Text = body;
        YesBtn.Content = yes;
        NoBtn.Content = no;
    }

    public static bool Show(Window owner, string heading, string body, string yes, string no) =>
        new AskDialog(heading, body, yes, no) { Owner = owner }.ShowDialog() == true;

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
