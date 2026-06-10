using System.IO;

namespace ImageGeneratorMacro.Models;

public class AppSettings
{
    public string PromptsFilePath { get; set; } = "prompts.txt";
    public string SaveFolderPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MegeMacro");
    public int IntervalSeconds { get; set; } = 90;
    public int MaxIterations { get; set; } = 0;
    public bool ShufflePrompts { get; set; } = false;
    public bool UseExistingChromeProfile { get; set; } = true;
    public string ChromeUserDataDir { get; set; } = "";
    public string TargetUrl { get; set; } = "https://mege.space";
    public SelectorSettings Selectors { get; set; } = new();
}

public class SelectorSettings
{
    // CSS 선택자 - mege.space 구조에 맞게 조정 필요
    public string PromptInput { get; set; } = "textarea";
    public string GenerateButton { get; set; } = "button[type='submit']";
    public string GenerateButtonText { get; set; } = "Generate";
    public string LoadingIndicator { get; set; } = ".loading,.spinner,[data-loading]";
    public string ImageOutput { get; set; } = ".result img,.output img,.generated-image img";
    public string DownloadButton { get; set; } = "a[download],button.download";
    public int WaitForGenerationSeconds { get; set; } = 180;
    public int WaitAfterClickSeconds { get; set; } = 5;
}
