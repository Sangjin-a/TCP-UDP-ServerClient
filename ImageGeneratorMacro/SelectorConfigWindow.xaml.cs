using System.Windows;
using System.Windows.Input;
using ImageGeneratorMacro.Models;

namespace ImageGeneratorMacro;

public partial class SelectorConfigWindow : Window
{
    public SelectorSettings Result { get; private set; } = new();

    public SelectorConfigWindow(SelectorSettings current)
    {
        InitializeComponent();
        PromptInputBox.Text = current.PromptInput;
        GenerateBtnBox.Text = current.GenerateButton;
        GenerateBtnTextBox.Text = current.GenerateButtonText;
        LoadingBox.Text = current.LoadingIndicator;
        ImageOutputBox.Text = current.ImageOutput;
        DownloadBtnBox.Text = current.DownloadButton;
        WaitTimeoutBox.Text = current.WaitForGenerationSeconds.ToString();
        WaitAfterClickBox.Text = current.WaitAfterClickSeconds.ToString();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result = new SelectorSettings
        {
            PromptInput = PromptInputBox.Text.Trim(),
            GenerateButton = GenerateBtnBox.Text.Trim(),
            GenerateButtonText = GenerateBtnTextBox.Text.Trim(),
            LoadingIndicator = LoadingBox.Text.Trim(),
            ImageOutput = ImageOutputBox.Text.Trim(),
            DownloadButton = DownloadBtnBox.Text.Trim(),
            WaitForGenerationSeconds = int.TryParse(WaitTimeoutBox.Text, out var t) ? t : 180,
            WaitAfterClickSeconds = int.TryParse(WaitAfterClickBox.Text, out var w) ? w : 5,
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var def = new SelectorSettings();
        PromptInputBox.Text = def.PromptInput;
        GenerateBtnBox.Text = def.GenerateButton;
        GenerateBtnTextBox.Text = def.GenerateButtonText;
        LoadingBox.Text = def.LoadingIndicator;
        ImageOutputBox.Text = def.ImageOutput;
        DownloadBtnBox.Text = def.DownloadButton;
        WaitTimeoutBox.Text = def.WaitForGenerationSeconds.ToString();
        WaitAfterClickBox.Text = def.WaitAfterClickSeconds.ToString();
    }

    private void NumberOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }
}
