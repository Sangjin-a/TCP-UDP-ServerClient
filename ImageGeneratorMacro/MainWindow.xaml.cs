using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using ImageGeneratorMacro.Models;
using ImageGeneratorMacro.Services;

namespace ImageGeneratorMacro;

public partial class MainWindow : Window
{
    private AppSettings _settings;
    private CancellationTokenSource? _cts;
    private Task? _macroTask;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Load();
        LoadSettingsToUI();
    }

    private void LoadSettingsToUI()
    {
        PromptsFileTextBox.Text = _settings.PromptsFilePath;
        SaveFolderTextBox.Text = _settings.SaveFolderPath;
        ChromeProfileTextBox.Text = _settings.ChromeUserDataDir;
        IntervalTextBox.Text = _settings.IntervalSeconds.ToString();
        MaxIterTextBox.Text = _settings.MaxIterations.ToString();
        TargetUrlTextBox.Text = _settings.TargetUrl;
        ShuffleCheckBox.IsChecked = _settings.ShufflePrompts;
    }

    private void SaveSettingsFromUI()
    {
        _settings.PromptsFilePath = PromptsFileTextBox.Text;
        _settings.SaveFolderPath = SaveFolderTextBox.Text;
        _settings.ChromeUserDataDir = ChromeProfileTextBox.Text;
        _settings.IntervalSeconds = int.TryParse(IntervalTextBox.Text, out var iv) ? Math.Max(10, iv) : 90;
        _settings.MaxIterations = int.TryParse(MaxIterTextBox.Text, out var mx) ? Math.Max(0, mx) : 0;
        _settings.TargetUrl = TargetUrlTextBox.Text.Trim().TrimEnd('/');
        _settings.ShufflePrompts = ShuffleCheckBox.IsChecked == true;
        SettingsService.Save(_settings);
    }

    private void BrowsePromptsFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "프롬프트 파일 선택",
            Filter = "텍스트 파일 (*.txt)|*.txt|모든 파일 (*.*)|*.*",
            InitialDirectory = Directory.Exists(Path.GetDirectoryName(_settings.PromptsFilePath) ?? "")
                ? Path.GetDirectoryName(_settings.PromptsFilePath) : Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dlg.ShowDialog() == true)
            PromptsFileTextBox.Text = dlg.FileName;
    }

    private void BrowseSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "이미지를 저장할 폴더를 선택하세요",
            SelectedPath = Directory.Exists(_settings.SaveFolderPath) ? _settings.SaveFolderPath : ""
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            SaveFolderTextBox.Text = dlg.SelectedPath;
    }

    private void BrowseChromeProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Chrome User Data 폴더 선택 (예: C:\\Users\\이름\\AppData\\Local\\Google\\Chrome\\User Data)",
            SelectedPath = ChromeProfileTextBox.Text
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            ChromeProfileTextBox.Text = dlg.SelectedPath;
    }

    private void SelectorConfigButton_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsFromUI();
        var win = new SelectorConfigWindow(_settings.Selectors);
        if (win.ShowDialog() == true)
        {
            _settings.Selectors = win.Result;
            SettingsService.Save(_settings);
            Log("선택자 설정이 저장되었습니다.");
        }
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsFromUI();

        if (!File.Exists(_settings.PromptsFilePath))
        {
            MessageBox.Show("프롬프트 파일을 찾을 수 없습니다.\n파일 경로를 확인하세요.", "오류",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var prompts = File.ReadAllLines(_settings.PromptsFilePath)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrEmpty(l) && !l.StartsWith('#'))
            .ToList();

        if (prompts.Count == 0)
        {
            MessageBox.Show("프롬프트 파일에 유효한 프롬프트가 없습니다.", "오류",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_settings.ShufflePrompts)
        {
            var rng = new Random();
            prompts = prompts.OrderBy(_ => rng.Next()).ToList();
        }

        SetRunningState(true);
        Log($"매크로 시작 - 프롬프트 {prompts.Count}개 로드됨");
        Log($"저장 폴더: {_settings.SaveFolderPath}");
        Log($"인터벌: {_settings.IntervalSeconds}초");
        if (_settings.MaxIterations > 0)
            Log($"최대 반복: {_settings.MaxIterations}회");
        Log(new string('─', 50));

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _macroTask = Task.Run(async () =>
        {
            using var browser = new BrowserAutomationService(_settings, msg => Dispatcher.Invoke(() => Log(msg)));
            try
            {
                browser.Initialize();

                int totalDone = 0;
                int promptIndex = 0;

                while (!ct.IsCancellationRequested)
                {
                    if (_settings.MaxIterations > 0 && totalDone >= _settings.MaxIterations)
                    {
                        Dispatcher.Invoke(() => Log($"최대 반복 횟수 {_settings.MaxIterations}회 완료."));
                        break;
                    }

                    var prompt = prompts[promptIndex % prompts.Count];
                    promptIndex++;
                    totalDone++;

                    Dispatcher.Invoke(() =>
                    {
                        UpdateProgress(totalDone, _settings.MaxIterations);
                        Log($"\n[{totalDone}] 프롬프트: {prompt.Truncate(80)}");
                    });

                    var success = await browser.GenerateImageAsync(prompt, totalDone, ct);

                    if (!ct.IsCancellationRequested)
                    {
                        var waitMsg = $"다음 생성까지 {_settings.IntervalSeconds}초 대기...";
                        Dispatcher.Invoke(() => Log(waitMsg));
                        await WaitWithCountdown(_settings.IntervalSeconds, ct);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Dispatcher.Invoke(() => Log("매크로가 중지되었습니다."));
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() => Log($"[치명적 오류] {ex.Message}"));
            }
            finally
            {
                Dispatcher.Invoke(() => SetRunningState(false));
            }
        }, ct);
    }

    private async Task WaitWithCountdown(int seconds, CancellationToken ct)
    {
        for (int i = seconds; i > 0 && !ct.IsCancellationRequested; i--)
        {
            Dispatcher.Invoke(() => StatusTextBlock.Text = $"대기 중... {i}초");
            await Task.Delay(1000, ct).ConfigureAwait(false);
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Log("중지 요청 - 현재 작업 완료 후 종료됩니다...");
    }

    private void ClearLogButton_Click(object sender, RoutedEventArgs e)
    {
        LogTextBox.Clear();
    }

    private void SetRunningState(bool running)
    {
        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
        SelectorConfigButton.IsEnabled = !running;
        StatusTextBlock.Text = running ? "실행 중..." : "대기 중";
    }

    private void UpdateProgress(int done, int max)
    {
        ProgressTextBlock.Text = max > 0 ? $"{done} / {max}" : $"{done} 완료";
    }

    private void Log(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        var line = $"[{timestamp}] {message}\n";
        LogTextBox.AppendText(line);
        LogScrollViewer.ScrollToEnd();
    }

    private void NumberOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts?.Cancel();
        SaveSettingsFromUI();
        base.OnClosed(e);
    }
}
